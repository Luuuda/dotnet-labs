using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Auth.Api.Data;

/// <summary>
/// Старт Auth Service: міграції IdentityDb, ролі User і Admin, обліковий запис адміністратора
/// (пароль — параметр AppHost auth-admin-password; без нього адміністратор не створюється).
/// </summary>
public static class IdentitySeeder
{
    public static readonly string[] Roles = [AuthRoles.User, AuthRoles.Admin];

    public static async Task SeedAsync(IServiceProvider services, IConfiguration config, ILogger logger, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.MigrateAsync(ct);
        logger.LogInformation("IdentityDb: міграції застосовано");

        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in Roles)
            if (!await roles.RoleExistsAsync(role))
            {
                await roles.CreateAsync(new IdentityRole(role));
                logger.LogInformation("Створено роль {Role}", role);
            }

        var adminPassword = config["Identity:AdminPassword"];
        if (string.IsNullOrWhiteSpace(adminPassword)) return;
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var email = config["Identity:AdminEmail"] ?? "admin@cinema.local";
        if (await users.FindByEmailAsync(email) is null)
        {
            var admin = new ApplicationUser
            {
                UserName = config["Identity:AdminUserName"] ?? "admin", Email = email, EmailConfirmed = true, FullName = "Адміністратор платформи"
            };
            var result = await users.CreateAsync(admin, adminPassword);
            if (!result.Succeeded)
            {
                logger.LogError("Адміністратора не створено: {Errors}", string.Join("; ", result.Errors.Select(e => e.Description)));
                return;
            }
            await users.AddToRolesAsync(admin, [AuthRoles.User, AuthRoles.Admin]);
            logger.LogInformation("Створено адміністратора {Email} (ролі User, Admin)", email);
        }
    }
}

public static class AuthRoles
{
    public const string User = "User";
    public const string Admin = "Admin";
}
