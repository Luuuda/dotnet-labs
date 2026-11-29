using System.Collections.Immutable;
using Pulumi;
using Pulumi.Keycloak.OpenId;

namespace Cinema.Keycloak;

/// <summary>Extension methods (п. 3.4): default scopes і protocol mappers clients винесено з коду стека.</summary>
public static class KeycloakExtensions
{
    /// <summary>Стандартні client scopes Keycloak (basic — claim sub, roles — realm_access.roles …).</summary>
    public static readonly string[] StandardScopes = ["basic", "profile", "email", "roles", "web-origins", "acr"];

    /// <summary>Default scopes client: стандартні + client scopes з audience mappers потрібних Resource Server-ів.</summary>
    public static Client WithDefaultScopes(this Client client, Output<string> realmId, ProviderResource provider,
        IEnumerable<ClientScope> apiScopes, params string[] extraScopes)
    {
        var scopeNames = Output.All(apiScopes.Select(s => s.Name).ToArray())
            .Apply(names => StandardScopes.Concat(names).Concat(extraScopes).Distinct().ToImmutableArray());
        _ = new ClientDefaultScopes($"{client.GetResourceName()}-default-scopes", new ClientDefaultScopesArgs
        {
            RealmId = realmId,
            ClientId = client.Id,
            DefaultScopes = scopeNames,
        }, new CustomResourceOptions { Provider = provider, DependsOn = apiScopes.Cast<Resource>().ToArray() });
        return client;
    }

    /// <summary>
    /// Protocol mapper ролей: realm-ролі ще й плоским claim «roles» (поруч з realm_access.roles) — сервіси бачать роль,
    /// навіть якщо в токені немає authorization.permissions (звичайний access token, не RPT).
    /// </summary>
    public static Client WithRealmRolesMapper(this Client client, Output<string> realmId, ProviderResource provider)
    {
        _ = new UserRealmRoleProtocolMapper($"{client.GetResourceName()}-roles-mapper", new UserRealmRoleProtocolMapperArgs
        {
            RealmId = realmId,
            ClientId = client.Id,
            Name = "realm-roles",
            ClaimName = "roles",
            Multivalued = true,
            AddToAccessToken = true,
            AddToIdToken = false,
            AddToUserinfo = true,
        }, new CustomResourceOptions { Provider = provider });
        return client;
    }

    /// <summary>
    /// Protocol mapper для claim <c>permissions</c>: усі permissions користувача (з атрибута групи його ролі, див.
    /// KeycloakStack) потрапляють у звичайний access token масивом <c>"permissions": ["orders:read", …]</c> —
    /// токен містить усі надані permissions і мікросервіс перевіряє їх локально, без окремого запиту RPT.
    /// </summary>
    public static Client WithPermissionsMapper(this Client client, Output<string> realmId, ProviderResource provider)
    {
        _ = new UserAttributeProtocolMapper($"{client.GetResourceName()}-permissions-mapper", new UserAttributeProtocolMapperArgs
        {
            RealmId = realmId,
            ClientId = client.Id,
            Name = "permissions",
            UserAttribute = "permissions",
            ClaimName = "permissions",
            ClaimValueType = "String",
            Multivalued = true,
            AggregateAttributes = true,
            AddToAccessToken = true,
            AddToIdToken = false,
            AddToUserinfo = true,
        }, new CustomResourceOptions { Provider = provider });
        return client;
    }

    /// <summary>Client scope «*_mgmt» з audience mapper: токен отримує aud = Resource Server (наприклад, orders-api).</summary>
    public static ClientScope AudienceScope(string name, string audience, Output<string> realmId, ProviderResource provider, Resource audienceClient)
    {
        var scope = new ClientScope(name, new ClientScopeArgs
        {
            RealmId = realmId,
            Name = name,
            Description = $"Доступ до {audience}: audience mapper",
            IncludeInTokenScope = true,
        }, new CustomResourceOptions { Provider = provider });
        _ = new AudienceProtocolMapper($"{name}-audience", new AudienceProtocolMapperArgs
        {
            RealmId = realmId,
            ClientScopeId = scope.Id,
            Name = $"audience-{audience}",
            IncludedClientAudience = audience,
            AddToAccessToken = true,
            AddToIdToken = false,
        }, new CustomResourceOptions { Provider = provider, DependsOn = { audienceClient } });
        return scope;
    }
}
