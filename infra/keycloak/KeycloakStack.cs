using System.Collections.Immutable;
using Pulumi;
using Pulumi.Keycloak;
using Pulumi.Keycloak.Inputs;
using Pulumi.Keycloak.OpenId;
using Pulumi.Keycloak.OpenId.Inputs;
using KcProvider = Pulumi.Keycloak.Provider;

namespace Cinema.Keycloak;

/// <summary>
/// Лаб. 09, Частина 3 (п. 3.2–3.6): увесь realm DevRealmDrivers як код.
/// <code>
/// Realm DevRealmDrivers
///  ├─ Clients:  orders.postman · orders.swagger · orders.bff · aggregator (factory pattern)
///  ├─ Resource Servers: orders-api · products-api · payments-api (+ reviews-api — лише audience)
///  │    scopes → resource → role policies → scope permissions (матриця PermissionMatrix)
///  ├─ Client scopes: orders_mgmt · products_mgmt · payments_mgmt · reviews_mgmt (audience mappers)
///  ├─ Realm roles: admin · manager · user · guest; composite platform-reader (client roles reader)
///  └─ Users: alice (admin) · bob, john.manager (manager) · carol (user) · dave (guest)
/// </code>
/// </summary>
public sealed class KeycloakStack : Stack
{
    public const string RealmName = "DevRealmDrivers";

    [Output] public Output<string> RealmUrl { get; set; }
    [Output] public Output<string> AdminConsoleUrl { get; set; }
    [Output] public Output<ImmutableDictionary<string, string>> ClientIds { get; set; }
    [Output] public Output<ImmutableDictionary<string, string>> ClientSecrets { get; set; }
    [Output] public Output<ImmutableArray<string>> Users { get; set; }

    public KeycloakStack()
    {
        var config = new Pulumi.Config();
        var keycloakUrl = config.Get("keycloakUrl") ?? "http://localhost:8080";
        var userPassword = config.RequireSecret("userPassword");
        var temporary = config.GetBoolean("temporaryPasswords") ?? true;

        // Provider з admin credentials (realm master, client admin-cli)
        var provider = new KcProvider("keycloak", new ProviderArgs
        {
            Url = keycloakUrl,
            ClientId = "admin-cli",
            Username = config.Get("adminUser") ?? "admin",
            Password = config.RequireSecret("adminPassword"),
            Realm = "master",
            InitialLogin = false,
        });
        var opts = new CustomResourceOptions { Provider = provider };

        // ---------- 3.2: realm ----------
        var realm = new Realm("dev-realm-drivers", new RealmArgs
        {
            RealmName = RealmName,
            Enabled = true,
            DisplayName = "Cinema Platform (DevRealmDrivers)",
            RegistrationAllowed = true,
            ResetPasswordAllowed = true,
            RememberMe = true,
            VerifyEmail = false,
            LoginWithEmailAllowed = true,
            LoginTheme = "keycloak",
            AccountTheme = "keycloak.v3",
            AdminTheme = "keycloak.v2",
            EmailTheme = "keycloak",
            AccessTokenLifespan = "15m",
            SsoSessionIdleTimeout = "30m",
        }, opts);
        var realmId = realm.Id;

        // ---------- 3.3: realm-ролі ----------
        var roles = PermissionMatrix.RealmRoles.ToDictionary(r => r, r => new Role($"role-{r}", new RoleArgs
        {
            RealmId = realmId,
            Name = r,
            Description = r switch
            {
                PermissionMatrix.Admin => "Адміністратор: усі permissions на всіх Resource Server-ах",
                PermissionMatrix.Manager => "Менеджер: читання, зміна, підтвердження / публікація",
                PermissionMatrix.User => "Користувач: власні замовлення, перегляд каталогу",
                _ => "Гість: лише перегляд каталогу",
            },
        }, opts));

        // ---------- 3.3: Resource Servers зі scopes і Permission Policies ----------
        var factory = new ClientFactory(realmId, provider);
        var readerRoles = new List<Role>();
        var resourceServers = new Dictionary<string, Client>();
        foreach (var rs in PermissionMatrix.ResourceServers)
        {
            var client = factory.ResourceServer(rs.ClientId, rs.DisplayName);
            resourceServers[rs.ClientId] = client;
            var rsId = client.ResourceServerId.Apply(id => id ?? "");

            // client-level роль для service accounts (читання), групується в composite realm role platform-reader
            Role? reader = null;
            if (rs.ServiceReadScopes.Length > 0)
            {
                reader = new Role($"{rs.ClientId}-reader", new RoleArgs
                {
                    RealmId = realmId, ClientId = client.Id, Name = "reader",
                    Description = $"Service account: читання {rs.ClientId}",
                }, opts);
                readerRoles.Add(reader);
            }

            var scopes = rs.ScopeRoles.Keys.ToDictionary(s => s, s => new ClientAuthorizationScope($"{rs.ClientId}-scope-{s.Replace(':', '-')}",
                new ClientAuthorizationScopeArgs { RealmId = realmId, ResourceServerId = rsId, Name = s, DisplayName = s }, opts));

            var resource = new ClientAuthorizationResource($"{rs.ClientId}-resource", new ClientAuthorizationResourceArgs
            {
                RealmId = realmId,
                ResourceServerId = rsId,
                Name = rs.ClientId,                                  // rsname у authorization.permissions токена
                DisplayName = rs.DisplayName,
                Scopes = rs.ScopeRoles.Keys.ToArray(),
                Uris = [$"/api/{rs.ClientId.Replace("-api", "")}/*"],
            }, new CustomResourceOptions { Provider = provider, DependsOn = scopes.Values.Cast<Resource>().ToList() });

            // role policy на кожну роль, що трапляється в матриці цього Resource Server
            var policies = rs.ScopeRoles.Values.SelectMany(r => r).Distinct().ToDictionary(role => role, role =>
                new ClientRolePolicy($"{rs.ClientId}-policy-{role}", new ClientRolePolicyArgs
                {
                    RealmId = realmId,
                    ResourceServerId = rsId,
                    Name = $"role-{role}",
                    Type = "role",
                    Logic = "POSITIVE",
                    DecisionStrategy = "UNANIMOUS",
                    Roles = [new ClientRolePolicyRoleArgs { Id = roles[role].Id, Required = true }],
                }, opts));
            ClientRolePolicy? readerPolicy = reader is null ? null : new ClientRolePolicy($"{rs.ClientId}-policy-reader",
                new ClientRolePolicyArgs
                {
                    RealmId = realmId, ResourceServerId = rsId, Name = "client-role-reader", Type = "role",
                    Logic = "POSITIVE", DecisionStrategy = "UNANIMOUS",
                    Roles = [new ClientRolePolicyRoleArgs { Id = reader.Id, Required = true }],
                }, opts);

            // scope permission: «хто отримує цей scope» = будь-яка з role-політик (AFFIRMATIVE)
            foreach (var (scopeName, scopeRoles) in rs.ScopeRoles)
            {
                var policyIds = scopeRoles.Select(r => policies[r].Id).ToList();
                if (readerPolicy is not null && rs.ServiceReadScopes.Contains(scopeName)) policyIds.Add(readerPolicy.Id);
                _ = new ClientAuthorizationPermission($"{rs.ClientId}-perm-{scopeName.Replace(':', '-')}", new ClientAuthorizationPermissionArgs
                {
                    RealmId = realmId,
                    ResourceServerId = rsId,
                    Name = $"{scopeName} permission",
                    Description = $"{scopeName}: {string.Join(", ", scopeRoles)}",
                    Type = "scope",
                    DecisionStrategy = "AFFIRMATIVE",
                    Resources = [resource.Id],
                    Scopes = [scopes[scopeName].Id],
                    Policies = policyIds,
                }, opts);
            }
        }
        var reviewsApi = factory.BearerOnlyApi("reviews-api", "Reviews API (reviews-api)");

        // composite realm role: група дозволів читання для service accounts
        var platformReader = new Role("role-platform-reader", new RoleArgs
        {
            RealmId = realmId,
            Name = "platform-reader",
            Description = "Composite: client-ролі reader усіх Resource Server-ів (для service accounts)",
            CompositeRoles = readerRoles.Select(r => r.Id).ToArray(),
        }, opts);

        // ---------- client scopes з audience mappers ----------
        var apiScopes = PermissionMatrix.ResourceServers
            .Select(rs => KeycloakExtensions.AudienceScope(rs.ClientScope, rs.ClientId, realmId, provider, resourceServers[rs.ClientId]))
            .Append(KeycloakExtensions.AudienceScope("reviews_mgmt", "reviews-api", realmId, provider, reviewsApi))
            .ToList();

        // ---------- 3.4: clients через factory + extension methods ----------
        var postman = factory.AuthorizationCode("orders.postman", "Postman (Authorization Code)",
                ["https://oauth.pstmn.io/v1/callback"], directAccessGrants: true)
            .WithDefaultScopes(realmId, provider, apiScopes)
            .WithRealmRolesMapper(realmId, provider)
            .WithPermissionsMapper(realmId, provider);
        var swagger = factory.PublicPkce("orders.swagger", "Swagger UI (PKCE)",
                ["http://localhost:5180/swagger/oauth2-redirect.html", "http://localhost:5280/swagger/oauth2-redirect.html"],
                ["http://localhost:5180", "http://localhost:5280"])
            .WithDefaultScopes(realmId, provider, apiScopes)
            .WithRealmRolesMapper(realmId, provider)
            .WithPermissionsMapper(realmId, provider);
        var bff = factory.AuthorizationCode("orders.bff", "Gateway BFF (Authorization Code)", ["http://localhost:5000/signin-oidc"])
            .WithDefaultScopes(realmId, provider, apiScopes)
            .WithRealmRolesMapper(realmId, provider)
            .WithPermissionsMapper(realmId, provider);
        var aggregator = factory.ClientCredentials("aggregator", "Platform.Aggregator (Client Credentials)")
            .WithDefaultScopes(realmId, provider, apiScopes.Where(s => s.GetResourceName() != "payments_mgmt"));
        _ = new ClientServiceAccountRealmRole("aggregator-platform-reader", new ClientServiceAccountRealmRoleArgs
        {
            RealmId = realmId,
            ServiceAccountUserId = aggregator.ServiceAccountUserId,
            Role = platformReader.Name,
        }, opts);

        // ---------- групи ролей: атрибут permissions (джерело для protocol mapper-а claim permissions) ----------
        // Значення обчислюється з тієї ж матриці, що й Permission Policies, тому claim permissions і RPT завжди збігаються.
        var groups = PermissionMatrix.RealmRoles.ToDictionary(r => r, r =>
        {
            var permissions = PermissionMatrix.PermissionsOf(r);
            var group = new Group($"group-{r}", new GroupArgs
            {
                RealmId = realmId,
                Name = $"{r}s",
                Attributes = permissions.Length == 0
                    ? new InputMap<string>()
                    : new InputMap<string> { ["permissions"] = string.Join("##", permissions) },   // ## — кілька значень атрибута
            }, opts);
            _ = new GroupRoles($"group-{r}-roles", new GroupRolesArgs
            {
                RealmId = realmId, GroupId = group.Id, RoleIds = [roles[r].Id], Exhaustive = true,
            }, opts);
            return group;
        });

        // ---------- 3.4: тестові користувачі (тимчасові паролі, підтверджений email, ролі) ----------
        var users = new List<string>();
        foreach (var (userName, first, last, role) in PermissionMatrix.Users)
        {
            var user = new User($"user-{userName}", new UserArgs
            {
                RealmId = realmId,
                Username = userName,
                Enabled = true,
                Email = $"{userName}@cinema.local",
                EmailVerified = true,
                FirstName = first,
                LastName = last,
                InitialPassword = new UserInitialPasswordArgs { Value = userPassword, Temporary = temporary },
            }, opts);
            _ = new UserRoles($"user-{userName}-roles", new UserRolesArgs
            {
                RealmId = realmId,
                UserId = user.Id,
                RoleIds = [roles[role].Id],
                Exhaustive = false,                                  // default-roles realm лишаються
            }, opts);
            _ = new UserGroups($"user-{userName}-groups", new UserGroupsArgs
            {
                RealmId = realmId,
                UserId = user.Id,
                GroupIds = [groups[role].Id],
                Exhaustive = false,
            }, opts);
            users.Add($"{userName} ({role})");
        }

        // ---------- 3.6: outputs ----------
        RealmUrl = Output.Create($"{keycloakUrl}/realms/{RealmName}");
        AdminConsoleUrl = Output.Create($"{keycloakUrl}/admin/master/console/#/{RealmName}");
        ClientIds = Output.All(postman.ClientId, swagger.ClientId, bff.ClientId, aggregator.ClientId,
                resourceServers["orders-api"].ClientId, resourceServers["products-api"].ClientId, resourceServers["payments-api"].ClientId)
            .Apply(ids => ids.ToImmutableDictionary(id => id, id => id));
        ClientSecrets = Output.Tuple(postman.ClientSecret, bff.ClientSecret, aggregator.ClientSecret)
            .Apply(t => ImmutableDictionary<string, string>.Empty
                .Add("orders.postman", t.Item1).Add("orders.bff", t.Item2).Add("aggregator", t.Item3));
        ClientSecrets = Output.CreateSecret(ClientSecrets);
        Users = Output.Create(users.ToImmutableArray());
    }
}
