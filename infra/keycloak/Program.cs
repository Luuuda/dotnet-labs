using Cinema.Keycloak;
using Pulumi;

// Лаб. 09, Частина 3: pulumi preview → pulumi up → pulumi stack output → (pulumi destroy)
return await Deployment.RunAsync<KeycloakStack>();
