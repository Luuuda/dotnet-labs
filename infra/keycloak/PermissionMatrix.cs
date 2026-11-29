namespace Cinema.Keycloak;

/// <summary>
/// Матриця з методички (таблиці 6–7): Resource Server-и, їхні scopes і які realm-ролі отримують кожен scope.
/// Pulumi перетворює її на Permission Policies Keycloak: на кожен scope — scope-permission з role-політиками.
/// payments-api видає permissions ЛИШЕ admin — платежі найчутливіший ресурс (свідоме рішення, не недогляд).
/// </summary>
public static class PermissionMatrix
{
    public const string Admin = "admin";
    public const string Manager = "manager";
    public const string User = "user";
    public const string Guest = "guest";
    public static readonly string[] RealmRoles = [Admin, Manager, User, Guest];

    public sealed record ResourceServer(string ClientId, string DisplayName, string ClientScope,
        IReadOnlyDictionary<string, string[]> ScopeRoles, string[] ServiceReadScopes);

    public static readonly ResourceServer[] ResourceServers =
    [
        new("orders-api", "Orders API (booking-api)", "orders_mgmt", new Dictionary<string, string[]>
        {
            ["orders:read"] = [Admin, Manager, User],
            ["orders:create"] = [Admin, User],
            ["orders:update"] = [Admin, Manager],
            ["orders:delete"] = [Admin],
            ["orders:approve"] = [Admin, Manager],
        }, ["orders:read"]),
        new("products-api", "Products API (catalog-api)", "products_mgmt", new Dictionary<string, string[]>
        {
            ["products:read"] = [Admin, Manager, User, Guest],
            ["products:create"] = [Admin],
            ["products:update"] = [Admin, Manager],
            ["products:delete"] = [Admin],
            ["products:publish"] = [Admin, Manager],
        }, ["products:read"]),
        new("payments-api", "Payments API (payments-api)", "payments_mgmt", new Dictionary<string, string[]>
        {
            ["payments:read"] = [Admin],
            ["payments:process"] = [Admin],
            ["payments:refund"] = [Admin],
        }, []),
    ];

    /// <summary>Усі permissions ролі на всіх Resource Server-ах (значення атрибута групи для mapper-а claim permissions).</summary>
    public static string[] PermissionsOf(string role) =>
        ResourceServers.SelectMany(rs => rs.ScopeRoles.Where(kv => kv.Value.Contains(role)).Select(kv => kv.Key)).ToArray();

    /// <summary>Тестові користувачі: по одному на кожну роль (+ john.manager з прикладу методички).</summary>
    public static readonly (string UserName, string FirstName, string LastName, string Role)[] Users =
    [
        ("alice", "Alice", "Admin", Admin),
        ("bob", "Bob", "Manager", Manager),
        ("john.manager", "John", "Manager", Manager),
        ("carol", "Carol", "User", User),
        ("dave", "Dave", "Guest", Guest),
    ];
}
