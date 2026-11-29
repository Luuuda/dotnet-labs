using System.Reflection;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using Payments.Api.Services;
using Platform.ServiceDefaults;
using Platform.ServiceDefaults.Security;

Console.OutputEncoding = Encoding.UTF8;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();   // Serilog, OpenTelemetry, health checks, service discovery

// --- Лаб. 09: автентифікація — три Identity Provider-и ----------------------------------------------------------------
// Схема за замовчуванням «Platform» за полем iss вибирає, яка схема перевірить токен. Кожна перевіряє підпис, issuer,
// audience і термін дії ЛОКАЛЬНО — без звернення до Identity Provider на кожен запит (ключі з discovery кешуються).
var jwtSettings = builder.Configuration.GetSection("Jwt");
var authServiceIssuer = jwtSettings["Issuer"] ?? PlatformAuth.DefaultAuthServiceIssuer;
var jwtSecret = jwtSettings["SecretKey"] is { Length: >= 32 } jwtSecretValue ? jwtSecretValue
    : builder.Environment.IsDevelopment() ? PlatformAuth.DevelopmentOnlySecret
    : throw new InvalidOperationException("Jwt:SecretKey (≥ 32 символи) не задано");
builder.Services.AddAuthentication(PlatformAuth.Scheme)
    .AddPolicyScheme(PlatformAuth.Scheme, "Auth Service / IdentityServer / Keycloak",
        o => o.ForwardDefaultSelector = context => PlatformAuth.SelectScheme(context, authServiceIssuer))
    // Частина 1: Auth Service (ASP.NET Identity) — ті самі issuer, audience і secret, що в Auth Service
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
    // Частина 2: Duende IdentityServer — Authority = URL IdentityServer, Audience = ApiResource «payments_api»;
    // ключі підпису — з /.well-known/openid-configuration
    .AddJwtBearer(PlatformAuth.IdentityServerScheme, options =>
    {
        options.Authority = builder.Configuration["IdentityServer:Authority"] ?? "http://localhost:5010";
        options.Audience = "payments_api";
        options.RequireHttpsMetadata = false;               // IdentityServer у розробці — HTTP
        options.MapInboundClaims = false;
        options.TokenValidationParameters.NameClaimType = "name";
        options.TokenValidationParameters.RoleClaimType = "role";
        options.Events = PlatformClaims.Events(PlatformAuth.IdentityServerScheme);
    })
    // Частина 3: Keycloak (Aspire.Keycloak.Authentication) — service discovery «keycloak», realm DevRealmDrivers,
    // Audience = Resource Server «payments-api»
    .AddKeycloakJwtBearer(serviceName: PlatformAuth.KeycloakServiceName, realm: PlatformAuth.KeycloakRealm,
        authenticationScheme: PlatformAuth.KeycloakScheme, configureOptions: options =>
    {
        options.Audience = "payments-api";
        if (builder.Environment.IsDevelopment())
            options.RequireHttpsMetadata = false;           // Keycloak у розробці — HTTP
        options.MapInboundClaims = false;
        options.TokenValidationParameters.NameClaimType = "preferred_username";
        options.TokenValidationParameters.RoleClaimType = "role";
        options.Events = PlatformClaims.Events(PlatformAuth.KeycloakScheme);
    });

// --- Лаб. 09: авторизація — політика на кожен permission (Частина 3) і на кожен OAuth-scope (Частина 2) -----------------
builder.Services.AddAuthorization(options =>
{
    foreach (var permission in Permissions.Payments.All)
        options.AddPolicy(permission, p => p.Requirements.Add(new PermissionRequirement(permission)));
    // Лаб. 09, Ч. 2: scope-based політика IdentityServer (API resource payments_api)
    options.AddPolicy(Scopes.PaymentsApi, p => p.Requirements.Add(new ScopeRequirement(Scopes.PaymentsApi)));
});
builder.Services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
builder.Services.AddSingleton<IAuthorizationHandler, ScopeAuthorizationHandler>();

builder.Services.AddSingleton<PaymentStore>();
builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new() { Title = "Cinema Payments API", Version = "v1",
        Description = "Лаб. 09: навчальний сервіс платежів (заглушки) — доступ лише з permissions payments:*." });
    options.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.Models.OpenApiSecurityScheme
    {
        Type = Microsoft.OpenApi.Models.SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT"
    });
    options.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
    {
        [new Microsoft.OpenApi.Models.OpenApiSecurityScheme { Reference = new Microsoft.OpenApi.Models.OpenApiReference
            { Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme, Id = "Bearer" } }] = []
    });
    var xml = Path.Combine(AppContext.BaseDirectory, $"{Assembly.GetExecutingAssembly().GetName().Name}.xml");
    if (File.Exists(xml)) options.IncludeXmlComments(xml);
});

var app = builder.Build();

app.UseCorrelationId();
app.UseExceptionHandler();
app.UseStatusCodePages();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(o => o.DocumentTitle = "Cinema Payments API");
}
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
app.MapDefaultEndpoints();
app.MapControllers();

app.Run();

/// <summary>Для API-тестів через WebApplicationFactory&lt;Program&gt;.</summary>
public partial class Program;
