using Microsoft.AspNetCore.Http;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Platform.ServiceDefaults.Security;

/// <summary>
/// Лаб. 09: три Identity Provider-и платформи і схеми автентифікації, якими сервіси перевіряють їхні токени.
/// <list type="table">
/// <item><term><see cref="AuthServiceScheme"/></term><description>Частина 1 — власний Auth Service (ASP.NET Identity):
/// симетричний ключ HS256, ті самі issuer / audience / secret у всіх сервісах;</description></item>
/// <item><term><see cref="IdentityServerScheme"/></term><description>Частина 2 — Duende IdentityServer: Authority + Audience
/// (ApiResource), ключі з /.well-known/openid-configuration;</description></item>
/// <item><term><see cref="KeycloakScheme"/></term><description>Частина 3 — Keycloak (realm DevRealmDrivers):
/// AddKeycloakJwtBearer через service discovery, Audience = Resource Server (orders-api …).</description></item>
/// </list>
/// Схема за замовчуванням <see cref="Scheme"/> — policy scheme: за полем <c>iss</c> (без перевірки підпису) вибирає,
/// яка з трьох схем перевірить токен. Кожна схема валідує підпис, issuer, audience і термін дії сама — локально,
/// без звернення до Identity Provider на кожен запит (ключі кешуються з discovery document).
/// </summary>
public static class PlatformAuth
{
    public const string Scheme = "Platform";
    public const string AuthServiceScheme = "AuthService";
    public const string IdentityServerScheme = "IdentityServer";
    public const string KeycloakScheme = "Keycloak";

    /// <summary>Issuer токенів Auth Service (Jwt:Issuer за замовчуванням).</summary>
    public const string DefaultAuthServiceIssuer = "cinema-auth-service";
    /// <summary>Audience токенів Auth Service (Jwt:Audience за замовчуванням) — уся платформа.</summary>
    public const string DefaultAuthServiceAudience = "cinema-platform";
    /// <summary>Realm Keycloak, який створює Pulumi (infra/keycloak).</summary>
    public const string KeycloakRealm = "DevRealmDrivers";
    /// <summary>
    /// Секрет HS256 лише для запуску без AppHost у Development / тестах. В AppHost усі сервіси отримують
    /// згенерований параметр jwt-secret (user secrets) через змінну Jwt__SecretKey.
    /// </summary>
    public const string DevelopmentOnlySecret = "development-only-secret-key-not-for-production-0123456789";

    /// <summary>Ім'я ресурсу Keycloak в AppHost (service discovery).</summary>
    public const string KeycloakServiceName = "keycloak";

    /// <summary>
    /// ForwardDefaultSelector policy-схеми: читає <c>iss</c> з Bearer-токена й повертає схему, що його перевірить.
    /// Без токена — схема Auth Service (результат NoResult → 401 там, де потрібна автентифікація).
    /// </summary>
    public static string SelectScheme(HttpContext context, string authServiceIssuer)
    {
        var header = context.Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return AuthServiceScheme;
        var raw = header["Bearer ".Length..].Trim();
        var handler = new JsonWebTokenHandler();
        if (!handler.CanReadToken(raw)) return AuthServiceScheme;
        var issuer = handler.ReadJsonWebToken(raw).Issuer ?? "";
        if (string.Equals(issuer, authServiceIssuer, StringComparison.Ordinal)) return AuthServiceScheme;
        if (issuer.Contains("/realms/", StringComparison.Ordinal)) return KeycloakScheme;
        return IdentityServerScheme;
    }
}
