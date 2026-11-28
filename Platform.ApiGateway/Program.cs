using System.Text;
using Microsoft.IdentityModel.Tokens;
using Platform.ApiGateway;
using Platform.ServiceDefaults.Security;
using Yarp.ReverseProxy.Transforms;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();                       // Serilog, OpenTelemetry, health checks, service discovery

// --- Лаб. 09: Gateway валідує JWT ПЕРЕД проксіюванням ---------------------------------------------------------------------
// Приймаються токени трьох Identity Provider-ів (схема «Platform» вибирає перевірку за полем iss). Маршрути з
// AuthorizationPolicy "default" (усе /api/** і /users/**) без валідного токена отримують 401 ще в Gateway; /auth/** —
// "anonymous" (login, register…; захищені /auth-ендпоінти перевіряє сам Auth Service). Далі заголовок Authorization
// пересилається сервісам без змін, і кожен сервіс валідує токен незалежно (варіант Б) — Gateway лише додатково додає
// X-User-Id / X-User-Name з перевіреного токена (варіант А, YARP transforms) для логів і простих сервісів.
var jwtSettings = builder.Configuration.GetSection("Jwt");
var authServiceIssuer = jwtSettings["Issuer"] ?? PlatformAuth.DefaultAuthServiceIssuer;
var jwtSecret = jwtSettings["SecretKey"] is { Length: >= 32 } jwtSecretValue ? jwtSecretValue
    : builder.Environment.IsDevelopment() ? PlatformAuth.DevelopmentOnlySecret
    : throw new InvalidOperationException("Jwt:SecretKey (≥ 32 символи) не задано");
string[] identityServerAudiences = [Scopes.OrdersApi, Scopes.ProductsApi, Scopes.ReviewsApi, Scopes.PaymentsApi];
string[] keycloakAudiences = [Permissions.Orders.ResourceServer, Permissions.Products.ResourceServer,
    Permissions.Payments.ResourceServer, "reviews-api"];

builder.Services.AddAuthentication(PlatformAuth.Scheme)
    .AddPolicyScheme(PlatformAuth.Scheme, "Auth Service / IdentityServer / Keycloak",
        o => o.ForwardDefaultSelector = context => PlatformAuth.SelectScheme(context, authServiceIssuer))
    .AddJwtBearer(PlatformAuth.AuthServiceScheme, options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = authServiceIssuer,
            ValidAudience = jwtSettings["Audience"] ?? PlatformAuth.DefaultAuthServiceAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = "unique_name",
            RoleClaimType = "role"
        };
        options.Events = PlatformClaims.Events(PlatformAuth.AuthServiceScheme);
    })
    .AddJwtBearer(PlatformAuth.IdentityServerScheme, options =>
    {
        options.Authority = builder.Configuration["IdentityServer:Authority"] ?? "http://localhost:5010";
        options.RequireHttpsMetadata = false;
        options.MapInboundClaims = false;
        options.TokenValidationParameters.ValidAudiences = identityServerAudiences;
        options.TokenValidationParameters.NameClaimType = "name";
        options.TokenValidationParameters.RoleClaimType = "role";
        options.Events = PlatformClaims.Events(PlatformAuth.IdentityServerScheme);
    })
    .AddKeycloakJwtBearer(serviceName: PlatformAuth.KeycloakServiceName, realm: PlatformAuth.KeycloakRealm,
        authenticationScheme: PlatformAuth.KeycloakScheme, configureOptions: options =>
    {
        if (builder.Environment.IsDevelopment())
            options.RequireHttpsMetadata = false;
        options.MapInboundClaims = false;
        options.TokenValidationParameters.ValidAudiences = keycloakAudiences;
        options.TokenValidationParameters.NameClaimType = "preferred_username";
        options.TokenValidationParameters.RoleClaimType = "role";
        options.Events = PlatformClaims.Events(PlatformAuth.KeycloakScheme);
    });
builder.Services.AddAuthorization();               // політика "default" = автентифікований користувач

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddServiceDiscoveryDestinationResolver()
    .AddTransforms(context => context.AddRequestTransform(transform =>
    {
        // Клієнт не може підставити власні X-User-* — Gateway завжди перезаписує їх даними перевіреного токена
        transform.ProxyRequest.Headers.Remove("X-User-Id");
        transform.ProxyRequest.Headers.Remove("X-User-Name");
        var user = transform.HttpContext.User;
        if (user.Identity?.IsAuthenticated == true)
        {
            if (user.UserId() is { } userId) transform.ProxyRequest.Headers.TryAddWithoutValidation("X-User-Id", userId);
            if (user.UserName() is { } userName)
                transform.ProxyRequest.Headers.TryAddWithoutValidation("X-User-Name", Uri.EscapeDataString(userName));
        }
        return ValueTask.CompletedTask;
    }));

var app = builder.Build();

app.UseCorrelationId();                             // ДО MapReverseProxy: генерує X-Correlation-Id на вході в систему
app.UseMiddleware<GatewayLoggingMiddleware>();       // маршрут, кластер, статус, тривалість, помилки сервісів
app.UseAuthentication();                            // Лаб. 09: валідація JWT до проксіювання
app.UseAuthorization();                             // Лаб. 09: AuthorizationPolicy маршрутів YARP

app.MapDefaultEndpoints();                          // /health, /alive

app.MapGet("/", (IConfiguration config) => Results.Ok(new
{
    service = "Cinema API Gateway",
    routes = config.GetSection("ReverseProxy:Routes").GetChildren()
        .Select(r => new { route = r.Key, path = r["Match:Path"], cluster = r["ClusterId"], authorization = r["AuthorizationPolicy"] })
})).ExcludeFromDescription();

app.MapReverseProxy();

app.Run();
