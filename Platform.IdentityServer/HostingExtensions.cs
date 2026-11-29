using Duende.IdentityServer.EntityFramework.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Platform.IdentityServer.Data;
using Platform.IdentityServer.Models;

namespace Platform.IdentityServer;

internal static class HostingExtensions
{
    /// <summary>
    /// Лаб. 09, Частина 2.1: IdentityServer з ASP.NET Identity і EF-сховищами на окремій базі IdentityServerDb.
    /// </summary>
    public static WebApplication ConfigureServices(this WebApplicationBuilder builder)
    {
        builder.Services.AddRazorPages();

        var connectionString = builder.Configuration.GetConnectionString("IdentityServerDb")
            ?? throw new InvalidOperationException("Connection string 'IdentityServerDb' is missing");
        var migrationsAssembly = typeof(Program).Assembly.GetName().Name;

        // ASP.NET Identity — користувачі IdentityServer (таблиці AspNetUsers, AspNetRoles, AspNetUserRoles, AspNetUserClaims)
        builder.Services.AddDbContext<ApplicationDbContext>(options =>
            options.UseSqlServer(connectionString, sql => sql.MigrationsAssembly(migrationsAssembly).EnableRetryOnFailure(5)));
        builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Lockout.MaxFailedAccessAttempts = 5;
            })
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddDefaultTokenProviders();

        builder.Services.AddIdentityServer(options =>
            {
                // Фіксований issuer: токени, отримані через http://localhost:5010 (Postman, Swagger) і через
                // service discovery (Aggregator), мають однаковий iss — сервіси перевіряють його за discovery document
                options.IssuerUri = builder.Configuration["IdentityServer:IssuerUri"];
                options.Events.RaiseErrorEvents = true;
                options.Events.RaiseInformationEvents = true;
                options.Events.RaiseFailureEvents = true;
                options.Events.RaiseSuccessEvents = true;
                options.EmitStaticAudienceClaim = false;
            })
            .AddAspNetIdentity<ApplicationUser>()
            // Configuration store: Clients, ClientSecrets, ApiResources, ApiScopes, IdentityResources
            .AddConfigurationStore(options =>
                options.ConfigureDbContext = b => b.UseSqlServer(connectionString,
                    sql => sql.MigrationsAssembly(migrationsAssembly)))
            // Operational store: PersistedGrants (refresh tokens, codes), DeviceCodes, Keys (ключі підпису)
            .AddOperationalStore(options =>
            {
                options.ConfigureDbContext = b => b.UseSqlServer(connectionString,
                    sql => sql.MigrationsAssembly(migrationsAssembly));
                options.EnableTokenCleanup = true;
                options.TokenCleanupInterval = 3600;
            })
            .AddLicenseSummary();

        builder.Services.AddHealthChecks().AddDbContextCheck<ApplicationDbContext>("identityserver-db",
            tags: ["database", "sql", Microsoft.Extensions.Hosting.Extensions.HealthTags.Ready]);

        return builder.Build();
    }

    public static WebApplication ConfigurePipeline(this WebApplication app)
    {
        app.UseCorrelationId();
        if (app.Environment.IsDevelopment()) app.UseDeveloperExceptionPage();

        app.UseStaticFiles();
        app.UseRouting();
        app.UseIdentityServer();         // /.well-known/openid-configuration, /connect/authorize, /connect/token …
        app.UseAuthorization();

        app.MapDefaultEndpoints();
        app.MapRazorPages().RequireAuthorization();
        return app;
    }
}
