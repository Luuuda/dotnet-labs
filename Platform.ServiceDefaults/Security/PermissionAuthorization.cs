using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;

namespace Platform.ServiceDefaults.Security;

/// <summary>Лаб. 09: вимога «у користувача є permission» (наприклад, orders:update).</summary>
public sealed class PermissionRequirement(string permission) : IAuthorizationRequirement
{
    public string Permission { get; } = permission;
}

/// <summary>
/// Лаб. 09, Частина 3 (п. 3.5): атрибут permission-based авторизації на endpoint.
/// <c>[RequirePermission("orders:update")]</c> = <c>[Authorize(Policy = "orders:update")]</c>; політику з такою назвою
/// і <see cref="PermissionRequirement"/> реєструє Program.cs сервісу.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = true, Inherited = true)]
public sealed class RequirePermissionAttribute : AuthorizeAttribute
{
    public RequirePermissionAttribute(string permission) : base(permission) => Permission = permission;
    public string Permission { get; }
}

/// <summary>
/// Лаб. 09, Частина 3: рішення «пропустити чи відхилити» мікросервіс приймає ЛОКАЛЬНО, лише з токена, без звернення
/// до Keycloak. Джерело permissions залежить від Identity Provider, що видав токен:
/// <list type="number">
/// <item><b>Keycloak</b> (RPT, Authorization Services): claim <c>authorization</c> =
/// <c>{"permissions":[{"rsname":"orders-api","scopes":["orders:read",…]}]}</c> — шукаємо scope у записі свого
/// Resource Server;</item>
/// <item><b>Keycloak</b> (звичайний access token): claim <c>permissions</c> = <c>["orders:read", …]</c>, який додає
/// protocol mapper permissions (infra/keycloak, KeycloakExtensions.WithPermissionsMapper);</item>
/// <item><b>IdentityServer</b>: OAuth-scopes (<c>orders.read</c> → orders:read; <c>orders.write</c> → create / update /
/// delete / approve; <c>orders_api</c> — лише читання);</item>
/// <item><b>Auth Service</b>: ролі з токена (Admin — усі permissions; User — як роль user у матриці).</item>
/// </list>
/// Немає потрібного permission → вимогу не виконано → 403 (а не 500).
/// </summary>
public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated == true && GrantedPermissions(context.User).Contains(requirement.Permission))
            context.Succeed(requirement);
        return Task.CompletedTask;
    }

    /// <summary>Усі permissions користувача з токена (з урахуванням того, хто видав токен).</summary>
    public static HashSet<string> GrantedPermissions(ClaimsPrincipal user)
    {
        var granted = new HashSet<string>(StringComparer.Ordinal);

        // 1) Keycloak: authorization.permissions[].scopes
        var authClaim = user.FindFirst("authorization")?.Value;
        if (authClaim is not null)
        {
            using var doc = JsonDocument.Parse(authClaim);
            if (doc.RootElement.TryGetProperty("permissions", out var permissions))
                foreach (var permission in permissions.EnumerateArray())
                    if (permission.TryGetProperty("scopes", out var scopes))
                        foreach (var scope in scopes.EnumerateArray())
                            if (scope.GetString() is { } s) granted.Add(s);
        }

        // 1б) Keycloak: claim permissions від protocol mapper-а (лише для токенів Keycloak — інші IdP його не видають)
        if (user.HasClaim(c => c.Type == PlatformClaims.TokenSource && c.Value == PlatformAuth.KeycloakScheme))
            foreach (var claim in user.FindAll("permissions"))
            {
                if (claim.Value.StartsWith('['))                                  // масив одним claim (залежить від handler-а JWT)
                {
                    using var array = JsonDocument.Parse(claim.Value);
                    foreach (var item in array.RootElement.EnumerateArray())
                        if (item.GetString() is { } v) granted.Add(v);
                }
                else granted.Add(claim.Value);
            }

        // 2) IdentityServer: OAuth-scopes
        foreach (var scope in user.FindAll("scope").SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)))
            switch (scope)
            {
                case Scopes.OrdersRead or Scopes.OrdersApi: granted.Add(Permissions.Orders.Read); break;
                case Scopes.OrdersWrite: granted.UnionWith(Permissions.Orders.All); break;
                case Scopes.ProductsRead or Scopes.ProductsApi: granted.Add(Permissions.Products.Read); break;
                case Scopes.ProductsWrite: granted.UnionWith(Permissions.Products.All); break;
                case Scopes.PaymentsApi: granted.UnionWith(Permissions.Payments.All); break;
            }

        // 3) Auth Service: ролі User / Admin. (Ролі Keycloak самі permissions не дають — лише authorization / permissions.)
        if (user.HasClaim(c => c.Type == PlatformClaims.TokenSource && c.Value == PlatformAuth.AuthServiceScheme))
        {
            if (user.IsInRole("Admin"))
            {
                granted.UnionWith(Permissions.Orders.All);
                granted.UnionWith(Permissions.Products.All);
                granted.UnionWith(Permissions.Payments.All);
            }
            else if (user.IsInRole("User"))
            {
                granted.Add(Permissions.Orders.Read);
                granted.Add(Permissions.Orders.Create);
                granted.Add(Permissions.Products.Read);
            }
        }
        return granted;
    }
}

/// <summary>Лаб. 09, Частина 2: вимога OAuth-scope (scope-based авторизація IdentityServer).</summary>
public sealed class ScopeRequirement(string scope) : IAuthorizationRequirement
{
    public string Scope { get; } = scope;
}

/// <summary>
/// Scope-based авторизація: <c>[Authorize(Policy = "orders.read")]</c>. Для токена IdentityServer потрібен сам scope
/// (<c>orders.read</c>, або ширший <c>orders.write</c> / <c>orders_api</c> для читання). Токени Auth Service і
/// Keycloak scope-ів IdentityServer не мають — для них той самий доступ визначається еквівалентними permissions,
/// тож один endpoint однаково захищений для всіх трьох Identity Provider-ів.
/// </summary>
public sealed class ScopeAuthorizationHandler : AuthorizationHandler<ScopeRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, ScopeRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true) return Task.CompletedTask;

        var scopes = context.User.FindAll("scope").SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToHashSet();
        var isApiScope = requirement.Scope.EndsWith("_api", StringComparison.Ordinal);   // payments_api — доступ до API загалом
        var resource = isApiScope ? requirement.Scope[..^4] : requirement.Scope.Split('.')[0];   // orders.read → orders
        var ok = scopes.Contains(requirement.Scope)
                 || (requirement.Scope.EndsWith(".read", StringComparison.Ordinal)
                     && (scopes.Contains(resource + ".write") || scopes.Contains(resource + "_api")));

        if (!ok && !context.User.HasClaim(c => c.Type == PlatformClaims.TokenSource && c.Value == PlatformAuth.IdentityServerScheme))
        {
            // Auth Service / Keycloak: еквівалент через permissions (read → <resource>:read, write → будь-який запис)
            var granted = PermissionAuthorizationHandler.GrantedPermissions(context.User);
            ok = isApiScope
                ? granted.Any(p => p.StartsWith(resource + ":", StringComparison.Ordinal))
                : requirement.Scope.EndsWith(".read", StringComparison.Ordinal)
                    ? granted.Contains(resource + ":read")
                    : granted.Any(p => p.StartsWith(resource + ":", StringComparison.Ordinal) && !p.EndsWith(":read", StringComparison.Ordinal));
        }
        if (ok) context.Succeed(requirement);
        return Task.CompletedTask;
    }
}
