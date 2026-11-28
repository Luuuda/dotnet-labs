using Duende.IdentityServer;
using Duende.IdentityServer.Models;

namespace Platform.IdentityServer;

/// <summary>
/// Лаб. 09, Частина 2.2: ресурси, scopes і clients IdentityServer. Під час старту <see cref="SeedData"/> синхронізує
/// цю конфігурацію з ConfigurationDbContext (таблиці Clients, ClientSecrets, ApiResources, ApiScopes, IdentityResources).
/// <para>Scopes дають fine-grained доступ: окремо читання (orders.read) і запис (orders.write) замість «все або нічого»;
/// orders_api — scope ресурсу «загалом» (у мікросервісах — лише читання).</para>
/// </summary>
public static class Config
{
    public const string RoleClaim = "role";

    public static IEnumerable<IdentityResource> IdentityResources =>
    [
        new IdentityResources.OpenId(),
        new IdentityResources.Profile(),
        new IdentityResources.Email(),
        new IdentityResource("roles", "Ролі користувача", [RoleClaim])
    ];

    public static IEnumerable<ApiScope> ApiScopes =>
    [
        new("orders_api", "Бронювання (orders-api): доступ до ресурсу"),
        new("orders.read", "Бронювання: читання"),
        new("orders.write", "Бронювання: створення, зміна, підтвердження, видалення"),
        new("products_api", "Каталог (products-api): доступ до ресурсу"),
        new("products.read", "Каталог: читання"),
        new("products.write", "Каталог: створення, зміна, публікація, видалення"),
        new("reviews_api", "Відгуки (reviews-api)"),
        new("payments_api", "Платежі (payments-api)")
    ];

    /// <summary>ApiResource на кожен мікросервіс: його ім'я — Audience (aud) токена, який сервіс перевіряє.</summary>
    public static IEnumerable<ApiResource> ApiResources =>
    [
        new("orders_api", "Orders API (booking-api)") { Scopes = { "orders_api", "orders.read", "orders.write" }, UserClaims = { "name", "email", RoleClaim } },
        new("products_api", "Products API (catalog-api)") { Scopes = { "products_api", "products.read", "products.write" }, UserClaims = { "name", "email", RoleClaim } },
        new("reviews_api", "Reviews API (reviews-api)") { Scopes = { "reviews_api" }, UserClaims = { "name", "email", RoleClaim } },
        new("payments_api", "Payments API (payments-api)") { Scopes = { "payments_api" }, UserClaims = { "name", "email", RoleClaim } }
    ];

    /// <summary>Три clients з методички: postman (Authorization Code), aggregator_service (Client Credentials), swagger (PKCE).</summary>
    public static IEnumerable<Client> Clients(IConfiguration config) =>
    [
        // Postman — Authorization Code (конфіденційний: secret), refresh tokens (offline_access)
        new Client
        {
            ClientId = "postman",
            ClientName = "Postman (Authorization Code)",
            AllowedGrantTypes = GrantTypes.Code,
            ClientSecrets = { new Secret((config["IdentityServer:PostmanClientSecret"] ?? "secret").Sha256()) },
            RedirectUris = { "https://oauth.pstmn.io/v1/callback" },
            AllowedScopes =
            {
                IdentityServerConstants.StandardScopes.OpenId, IdentityServerConstants.StandardScopes.Profile,
                IdentityServerConstants.StandardScopes.Email, "roles",
                "orders_api", "orders.read", "orders.write", "products_api", "products.read", "products.write", "reviews_api"
            },
            AllowOfflineAccess = true,
            RequireConsent = false,
            AccessTokenLifetime = 900                                  // 15 хвилин, як у Auth Service
        },
        // Aggregator — Client Credentials (service-to-service): без користувача, токен лише з ідентичністю сервісу
        new Client
        {
            ClientId = "aggregator_service",
            ClientName = "Platform.Aggregator (Client Credentials)",
            AllowedGrantTypes = GrantTypes.ClientCredentials,
            ClientSecrets = { new Secret((config["IdentityServer:AggregatorClientSecret"] ?? "aggregator_secret").Sha256()) },
            AllowedScopes = { "orders_api", "products_api", "reviews_api" },
            AccessTokenLifetime = 900
        },
        // Swagger UI — public client (без secret), обов'язковий PKCE
        new Client
        {
            ClientId = "swagger",
            ClientName = "Swagger UI (public client + PKCE)",
            AllowedGrantTypes = GrantTypes.Code,
            RequirePkce = true,
            RequireClientSecret = false,
            RedirectUris = (config["IdentityServer:SwaggerRedirectUris"] ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries),
            AllowedCorsOrigins = (config["IdentityServer:SwaggerCorsOrigins"] ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries),
            AllowedScopes = { IdentityServerConstants.StandardScopes.OpenId, IdentityServerConstants.StandardScopes.Profile, "orders_api" },
            RequireConsent = false,
            AccessTokenLifetime = 900
        }
    ];
}
