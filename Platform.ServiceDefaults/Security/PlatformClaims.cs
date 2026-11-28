using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace Platform.ServiceDefaults.Security;

/// <summary>Лаб. 09: claims, якими сервіси користуються в бізнес-логіці, незалежно від Identity Provider-а.</summary>
public static class PlatformClaims
{
    /// <summary>Службовий claim: яка схема перевірила токен (AuthService / IdentityServer / Keycloak).</summary>
    public const string TokenSource = "token_source";

    /// <summary>
    /// Події JwtBearer для кожної схеми: після успішної перевірки токена додають <see cref="TokenSource"/> і для Keycloak
    /// переносять ролі з <c>realm_access.roles</c> у стандартні role-claims (щоб працювали IsInRole / [Authorize(Roles)]).
    /// </summary>
    public static JwtBearerEvents Events(string scheme) => new()
    {
        OnTokenValidated = context =>
        {
            if (context.Principal?.Identity is not ClaimsIdentity identity) return Task.CompletedTask;
            identity.AddClaim(new Claim(TokenSource, scheme));
            var realmAccess = identity.FindFirst("realm_access")?.Value;
            if (realmAccess is not null)
            {
                using var doc = JsonDocument.Parse(realmAccess);
                if (doc.RootElement.TryGetProperty("roles", out var roles))
                    foreach (var role in roles.EnumerateArray())
                        if (role.GetString() is { } r) identity.AddClaim(new Claim(identity.RoleClaimType, r));
            }
            return Task.CompletedTask;
        }
    };

    /// <summary>Ідентифікатор користувача: sub (усі три IdP). Для Client Credentials користувача немає — null.</summary>
    public static string? UserId(this ClaimsPrincipal user) =>
        user.FindFirst("sub")?.Value ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value;

    public static string? UserName(this ClaimsPrincipal user) =>
        user.FindFirst("unique_name")?.Value ?? user.FindFirst("preferred_username")?.Value
        ?? user.FindFirst("name")?.Value ?? user.FindFirst(ClaimTypes.Name)?.Value ?? user.FindFirst("client_id")?.Value;

    public static string? Email(this ClaimsPrincipal user) =>
        user.FindFirst("email")?.Value ?? user.FindFirst(ClaimTypes.Email)?.Value;

    /// <summary>
    /// Чи бачить користувач дані всіх клієнтів: адміністратор / менеджер, або сервіс (Client Credentials — без sub).
    /// Звичайний користувач бачить лише власні записи.
    /// </summary>
    public static bool SeesAllData(this ClaimsPrincipal user) =>
        user.IsInRole("Admin") || user.IsInRole("admin") || user.IsInRole("manager") || user.UserId() is null;
}
