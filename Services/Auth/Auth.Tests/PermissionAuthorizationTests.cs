using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Platform.ServiceDefaults.Security;

namespace Auth.Tests;

/// <summary>
/// Лаб. 09, Частина 3: мікросервіс приймає рішення ЛОКАЛЬНО — лише з токена. Матриця з таблиць 3.3.1–3.3.3:
/// manager — PUT /orders/{id} так, DELETE /orders/{id} ні; payments — лише admin.
/// </summary>
public sealed class PermissionAuthorizationTests
{
    private static ClaimsPrincipal KeycloakUser(string role, string authorizationJson) => new(new ClaimsIdentity(
    [
        new Claim("sub", "kc-" + role), new Claim("role", role), new Claim(PlatformClaims.TokenSource, PlatformAuth.KeycloakScheme),
        new Claim("authorization", authorizationJson, "JSON")
    ], "Keycloak", "preferred_username", "role"));

    private const string ManagerRpt = """
        {"permissions":[{"rsname":"orders-api","scopes":["orders:read","orders:update","orders:approve"]},
                        {"rsname":"products-api","scopes":["products:read","products:update","products:publish"]}]}
        """;

    private static async Task<bool> AllowedAsync(ClaimsPrincipal user, IAuthorizationRequirement requirement)
    {
        var context = new AuthorizationHandlerContext([requirement], user, null);
        IAuthorizationHandler handler = requirement is PermissionRequirement ? new PermissionAuthorizationHandler() : new ScopeAuthorizationHandler();
        await handler.HandleAsync(context);
        return context.HasSucceeded;
    }

    [Theory]
    [InlineData("orders:read", true)]
    [InlineData("orders:update", true)]      // PUT /orders/{id} → 200
    [InlineData("orders:approve", true)]
    [InlineData("orders:delete", false)]     // DELETE /orders/{id} → 403
    [InlineData("orders:create", false)]
    [InlineData("products:publish", true)]
    [InlineData("payments:read", false)]     // платежі — лише admin
    public async Task Keycloak_manager_permissions_follow_the_matrix(string permission, bool expected) =>
        Assert.Equal(expected, await AllowedAsync(KeycloakUser("manager", ManagerRpt), new PermissionRequirement(permission)));

    [Fact]
    public async Task Keycloak_token_without_authorization_claim_gets_nothing()
    {
        var plain = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("sub", "x"), new Claim("role", "admin"), new Claim(PlatformClaims.TokenSource, PlatformAuth.KeycloakScheme)], "Keycloak", null, "role"));
        Assert.False(await AllowedAsync(plain, new PermissionRequirement(Permissions.Orders.Read)));
    }

    [Theory]
    [InlineData("orders:update", true)]
    [InlineData("products:publish", true)]
    [InlineData("orders:delete", false)]
    [InlineData("payments:read", false)]
    public async Task Keycloak_permissions_claim_from_protocol_mapper(string permission, bool expected)
    {
        // звичайний access token manager: claim permissions (multivalued) від mapper-а, без authorization (не RPT)
        var claims = new[] { "orders:read", "orders:update", "orders:approve", "products:read", "products:update", "products:publish" }
            .Select(p => new Claim("permissions", p))
            .Append(new Claim("sub", "kc-manager")).Append(new Claim("role", "manager"))
            .Append(new Claim(PlatformClaims.TokenSource, PlatformAuth.KeycloakScheme));
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "Keycloak", "preferred_username", "role"));
        Assert.Equal(expected, await AllowedAsync(user, new PermissionRequirement(permission)));
    }

    [Fact]
    public async Task Permissions_claim_is_ignored_for_other_identity_providers()
    {
        var forged = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("sub", "u1"), new Claim("permissions", "payments:refund"),
             new Claim(PlatformClaims.TokenSource, PlatformAuth.AuthServiceScheme)], "AuthService", "unique_name", "role"));
        Assert.False(await AllowedAsync(forged, new PermissionRequirement(Permissions.Payments.Refund)));
    }

    [Theory]
    [InlineData("Admin", "payments:refund", true)]
    [InlineData("Admin", "orders:delete", true)]
    [InlineData("User", "orders:create", true)]
    [InlineData("User", "orders:update", false)]
    [InlineData("User", "payments:read", false)]
    public async Task Auth_service_roles_map_to_permissions(string role, string permission, bool expected)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("sub", "u1"), new Claim("role", role), new Claim(PlatformClaims.TokenSource, PlatformAuth.AuthServiceScheme)],
            "AuthService", "unique_name", "role"));
        Assert.Equal(expected, await AllowedAsync(user, new PermissionRequirement(permission)));
    }

    [Theory]
    [InlineData("orders_api", "orders.read", true)]    // aggregator_service: scope ресурсу дає читання
    [InlineData("orders_api", "orders.write", false)]
    [InlineData("orders.write", "orders.read", true)]
    [InlineData("products_api", "orders.read", false)]
    [InlineData("payments_api", "payments_api", true)]
    [InlineData("orders_api", "payments_api", false)]
    public async Task IdentityServer_scope_policies(string scope, string policy, bool expected)
    {
        var client = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("client_id", "aggregator_service"), new Claim("scope", scope),
             new Claim(PlatformClaims.TokenSource, PlatformAuth.IdentityServerScheme)], "IdentityServer"));
        Assert.Equal(expected, await AllowedAsync(client, new ScopeRequirement(policy)));
    }

    [Theory]
    [InlineData("admin", true)]
    [InlineData("manager", false)]
    public async Task Payments_api_scope_policy_for_keycloak_tokens(string role, bool expected)
    {
        var rpt = role == "admin" ? """{"permissions":[{"rsname":"payments-api","scopes":["payments:read"]}]}""" : ManagerRpt;
        Assert.Equal(expected, await AllowedAsync(KeycloakUser(role, rpt), new ScopeRequirement(Scopes.PaymentsApi)));
    }

    [Fact]
    public void Client_credentials_token_has_no_user_and_sees_all_data()
    {
        var client = new ClaimsPrincipal(new ClaimsIdentity([new Claim("client_id", "aggregator_service")], "IdentityServer"));
        Assert.Null(client.UserId());
        Assert.True(client.SeesAllData());
    }
}
