using Pulumi;
using Pulumi.Keycloak.OpenId;

namespace Cinema.Keycloak;

/// <summary>
/// Factory pattern для clients Keycloak (п. 3.4): однакові налаштування кожного типу client в одному місці.
/// </summary>
public sealed class ClientFactory(Output<string> realmId, ProviderResource provider)
{
    private CustomResourceOptions Opts => new() { Provider = provider };

    /// <summary>Authorization Code Flow, конфіденційний client (Postman, BFF). Direct Access Grants — для демонстрації / тестів.</summary>
    public Client AuthorizationCode(string clientId, string name, string[] redirectUris, bool directAccessGrants = false) =>
        new(clientId, new ClientArgs
        {
            RealmId = realmId,
            ClientId = clientId,
            Name = name,
            Enabled = true,
            AccessType = "CONFIDENTIAL",
            StandardFlowEnabled = true,
            DirectAccessGrantsEnabled = directAccessGrants,
            ValidRedirectUris = redirectUris,
            FullScopeAllowed = true,
        }, Opts);

    /// <summary>Authorization Code + PKCE, public client без secret (Swagger UI, SPA).</summary>
    public Client PublicPkce(string clientId, string name, string[] redirectUris, string[] webOrigins) =>
        new(clientId, new ClientArgs
        {
            RealmId = realmId,
            ClientId = clientId,
            Name = name,
            Enabled = true,
            AccessType = "PUBLIC",
            StandardFlowEnabled = true,
            PkceCodeChallengeMethod = "S256",
            ValidRedirectUris = redirectUris,
            WebOrigins = webOrigins,
            FullScopeAllowed = true,
        }, Opts);

    /// <summary>Client Credentials Flow (service account): сервіс-до-сервісу, без користувача.</summary>
    public Client ClientCredentials(string clientId, string name) =>
        new(clientId, new ClientArgs
        {
            RealmId = realmId,
            ClientId = clientId,
            Name = name,
            Enabled = true,
            AccessType = "CONFIDENTIAL",
            StandardFlowEnabled = false,
            ServiceAccountsEnabled = true,
            FullScopeAllowed = true,
        }, Opts);

    /// <summary>
    /// Resource Server: client з увімкненою Authorization (Authorization Services) — на ньому визначаються scopes,
    /// resources, policies і permissions; Policy Enforcement Mode ENFORCING, Decision Strategy AFFIRMATIVE.
    /// </summary>
    public Client ResourceServer(string clientId, string name) =>
        new(clientId, new ClientArgs
        {
            RealmId = realmId,
            ClientId = clientId,
            Name = name,
            Enabled = true,
            AccessType = "CONFIDENTIAL",
            StandardFlowEnabled = false,
            ServiceAccountsEnabled = true,                    // обов'язково для Authorization Services
            Authorization = new Pulumi.Keycloak.OpenId.Inputs.ClientAuthorizationArgs
            {
                PolicyEnforcementMode = "ENFORCING",
                DecisionStrategy = "AFFIRMATIVE",
                AllowRemoteResourceManagement = false,
            },
        }, Opts);

    /// <summary>API без власних permissions (reviews-api): лише audience для токенів.</summary>
    public Client BearerOnlyApi(string clientId, string name) =>
        new(clientId, new ClientArgs
        {
            RealmId = realmId,
            ClientId = clientId,
            Name = name,
            Enabled = true,
            AccessType = "CONFIDENTIAL",
            StandardFlowEnabled = false,
        }, Opts);
}
