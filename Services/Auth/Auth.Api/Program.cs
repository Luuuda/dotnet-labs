using System.Reflection;
using System.Text;
using Auth.Api.Data;
using Auth.Api.Options;
using Auth.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Platform.ServiceDefaults;
using Platform.ServiceDefaults.Security;
using static Microsoft.Extensions.Hosting.Extensions;

Console.OutputEncoding = Encoding.UTF8;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();   // Serilog, OpenTelemetry, health checks, service discovery (Platform.ServiceDefaults)

// --- Лаб. 09, Частина 1.1: база IdentityDb (AppHost: sql.AddDatabase("IdentityDb") + WithReference) ------------------
var connectionString = builder.Configuration.GetConnectionString("IdentityDb")
    ?? throw new InvalidOperationException("Connection string 'IdentityDb' is missing");
builder.Services.AddDbContext<ApplicationDbContext>(o => o.UseSqlServer(connectionString,
    sql => sql.EnableRetryOnFailure(5)));

// ASP.NET Identity: вимоги до пароля, lockout, обов'язкове підтвердження email, токени (email / reset) з терміном дії
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.Password.RequiredLength = 8;
    options.Password.RequireDigit = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireNonAlphanumeric = false;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    options.Lockout.AllowedForNewUsers = true;
    options.User.RequireUniqueEmail = true;
    options.SignIn.RequireConfirmedEmail = true;          // login для EmailConfirmed = false заблоковано
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders();
// Токени підтвердження email і скидання пароля: термін дії; одноразовість — через security stamp (AuthController)
builder.Services.Configure<DataProtectionTokenProviderOptions>(o =>
    o.TokenLifespan = TimeSpan.FromHours(builder.Configuration.GetValue("Identity:EmailTokenLifespanHours", 24)));

// --- Лаб. 09, Частина 1.1–1.2: JWT -------------------------------------------------------------------------------------
var jwtSettings = builder.Configuration.GetSection(JwtSettings.Section);
var secretKey = jwtSettings["SecretKey"] is { Length: >= 32 } s ? s
    : builder.Environment.IsDevelopment() ? PlatformAuth.DevelopmentOnlySecret
    : throw new InvalidOperationException("Jwt:SecretKey (≥ 32 символи) не задано");
builder.Services.Configure<JwtSettings>(jwtSettings);
builder.Services.PostConfigure<JwtSettings>(o => o.SecretKey = secretKey);

// AddIdentity реєструє cookie-схеми і робить їх схемами за замовчуванням (challenge = 302 на /Account/Login).
// API працює лише з JWT, тому всі дефолтні схеми явно перевизначаються на Bearer: без токена — 401, без ролі — 403.
builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultForbidScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;                    // claims як у токені: sub, unique_name, role
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwtSettings["Issuer"],
            ValidAudience = jwtSettings["Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = "unique_name",
            RoleClaimType = "role"
        };
        options.Events = PlatformClaims.Events(PlatformAuth.AuthServiceScheme);
    });
builder.Services.AddAuthorization();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IJwtTokenService, JwtTokenService>();
builder.Services.AddScoped<TokenIssuer>();
builder.Services.AddSingleton<IEmailSender, MockEmailSender>();   // development: лист у лог і GET /auth/dev/emails

builder.Services.AddHealthChecks()
    .AddSqlServer(connectionString, name: "identity-db", tags: ["database", "sql", HealthTags.Ready], timeout: TimeSpan.FromSeconds(3));

builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new() { Title = "Cinema Auth API", Version = "v1",
        Description = "Лаб. 09: ASP.NET Identity + JWT — реєстрація, вхід, refresh tokens, email, паролі, ролі." });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT",
        Description = "Access token з POST /auth/login"
    });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        [new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = []
    });
    var xml = Path.Combine(AppContext.BaseDirectory, $"{Assembly.GetExecutingAssembly().GetName().Name}.xml");
    if (File.Exists(xml)) options.IncludeXmlComments(xml);
});

var app = builder.Build();

app.UseCorrelationId();
app.UseExceptionHandler();
app.UseStatusCodePages();

// Міграції IdentityDb, ролі User / Admin, адміністратор (Identity:AdminPassword)
await app.RunWithRetryAsync("Міграції й сідінг Identity", () => IdentitySeeder.SeedAsync(app.Services, app.Configuration, app.Logger));   // Лаб. 10

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(o => o.DocumentTitle = "Cinema Auth API");
}

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
app.MapDefaultEndpoints();
app.MapControllers();

app.Run();

/// <summary>Для API-тестів через WebApplicationFactory&lt;Program&gt;.</summary>
public partial class Program;
