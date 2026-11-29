using System.Security.Claims;
using Duende.IdentityModel;
using Duende.IdentityServer.EntityFramework.DbContexts;
using Duende.IdentityServer.EntityFramework.Mappers;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Platform.IdentityServer.Data;
using Platform.IdentityServer.Models;

namespace Platform.IdentityServer;

/// <summary>
/// Старт IdentityServer: міграції трьох контекстів (ApplicationDbContext, ConfigurationDbContext,
/// PersistedGrantDbContext), синхронізація конфігурації з <see cref="Config"/> і тестові користувачі alice / bob.
/// </summary>
public static class SeedData
{
    public static async Task EnsureSeedDataAsync(WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("Platform.IdentityServer.Seed");

        await services.GetRequiredService<PersistedGrantDbContext>().Database.MigrateAsync();
        await services.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();
        var configDb = services.GetRequiredService<ConfigurationDbContext>();
        await configDb.Database.MigrateAsync();
        logger.LogInformation("IdentityServerDb: міграції PersistedGrant, Configuration, Application застосовано");

        // Конфігурація з коду — джерело істини: записи з тими самими іменами замінюються (зміни в Config.cs / секретах AppHost
        // потрапляють у БД після перезапуску)
        foreach (var client in Config.Clients(app.Configuration))
        {
            var existing = await configDb.Clients.Where(c => c.ClientId == client.ClientId).ToListAsync();
            configDb.Clients.RemoveRange(existing);
            configDb.Clients.Add(client.ToEntity());
        }
        foreach (var resource in Config.IdentityResources)
        {
            configDb.IdentityResources.RemoveRange(await configDb.IdentityResources.Where(r => r.Name == resource.Name).ToListAsync());
            configDb.IdentityResources.Add(resource.ToEntity());
        }
        foreach (var scopeModel in Config.ApiScopes)
        {
            configDb.ApiScopes.RemoveRange(await configDb.ApiScopes.Where(s => s.Name == scopeModel.Name).ToListAsync());
            configDb.ApiScopes.Add(scopeModel.ToEntity());
        }
        foreach (var resource in Config.ApiResources)
        {
            configDb.ApiResources.RemoveRange(await configDb.ApiResources.Where(r => r.Name == resource.Name).ToListAsync());
            configDb.ApiResources.Add(resource.ToEntity());
        }
        await configDb.SaveChangesAsync();
        logger.LogInformation("Конфігурацію IdentityServer синхронізовано: {Clients} clients, {Scopes} API scopes, {Resources} API resources",
            Config.Clients(app.Configuration).Count(), Config.ApiScopes.Count(), Config.ApiResources.Count());

        var password = app.Configuration["IdentityServer:DemoUserPassword"] ?? "Pass123$";
        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { "admin", "user" })
            if (!await roles.RoleExistsAsync(role)) await roles.CreateAsync(new IdentityRole(role));
        await EnsureUserAsync(users, "alice", "alice@cinema.local", "Alice Smith", password, "admin", logger);
        await EnsureUserAsync(users, "bob", "bob@cinema.local", "Bob Smith", password, "user", logger);
    }

    private static async Task EnsureUserAsync(UserManager<ApplicationUser> users, string userName, string email, string name,
        string password, string role, ILogger logger)
    {
        if (await users.FindByNameAsync(userName) is not null) return;
        var user = new ApplicationUser { UserName = userName, Email = email, EmailConfirmed = true };
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            logger.LogError("Користувача {UserName} не створено: {Errors}", userName, string.Join("; ", result.Errors.Select(e => e.Description)));
            return;
        }
        await users.AddClaimsAsync(user, [new Claim(JwtClaimTypes.Name, name), new Claim(JwtClaimTypes.Email, email)]);
        await users.AddToRoleAsync(user, role);
        logger.LogInformation("Створено тестового користувача IdentityServer {UserName} (роль {Role})", userName, role);
    }
}
