// Лаб. 10: підготовка моделі AppHost до публікації в Kubernetes (aspirate generate → aspirate-output).
// Усе тут діє лише в режимі публікації (dotnet run --publisher manifest, який викликає aspirate);
// локальний запуск через Aspire (dotnet run) не змінюється.

using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

public static class KubernetesPublishExtensions
{
    private static readonly System.Text.RegularExpressions.Regex ConnectionPropertyKey =
        new("^[A-Z0-9_]+_(HOST|PORT|USERNAME|PASSWORD|URI|JDBCCONNECTIONSTRING|DATABASENAME)$");

    /// <summary>
    /// Проєкт-мікросервіс для Kubernetes:
    /// <list type="bullet">
    /// <item>сервісу передаються лише рядки підключення і адреси service discovery (без *_HOST / *_PASSWORD / *_URI —
    /// властивостей підключення Aspire 13, які aspirate поклав би у відкритий ConfigMap: aspirate ховає в Secret лише
    /// ConnectionStrings__*);</item>
    /// <item>у режимі публікації прибираються endpoint "https", який Aspire додає за замовчуванням (Kestrel у поді
    /// слухає лише HTTP, TLS — на ingress), і "public" — фіксований локальний порт Gateway 5000.</item>
    /// </list>
    /// </summary>
    public static IResourceBuilder<ProjectResource> ForKubernetes(this IResourceBuilder<ProjectResource> project)
    {
        if (project.ApplicationBuilder.ExecutionContext.IsPublishMode)
        {
            project.WithReferenceEnvironment(ReferenceEnvironmentInjectionFlags.ConnectionString | ReferenceEnvironmentInjectionFlags.ServiceDiscovery);

            // Навчальний кластер — середовище Staging (у Production сідінг каталогу вимкнено кодом, а /api/products
            // у контрольній точці має повертати товари)
            project.WithEnvironment("ASPNETCORE_ENVIRONMENT", "Staging");

            // Властивості підключення Aspire 13 (CATALOGDB_HOST, REDIS_PASSWORD, MESSAGING_URI …) сервісам не потрібні —
            // вони читають ConnectionStrings:*. Callback стоїть після WithReference, тож прибирає вже додані змінні.
            project.WithEnvironment(context =>
            {
                foreach (var key in context.EnvironmentVariables.Keys.Where(k => ConnectionPropertyKey.IsMatch(k)).ToList())
                    context.EnvironmentVariables.Remove(key);
            });

            // "https" (Aspire додає за замовчуванням) і "public" (фіксований локальний порт Gateway 5000) у кластері зайві:
            // под слухає один HTTP-порт, а доступ ззовні — через Service / port-forward.
            var extra = project.Resource.Annotations.OfType<EndpointAnnotation>()
                .Where(e => e.Name is "https" or "public")
                .ToList();
            foreach (var endpoint in extra)
                project.Resource.Annotations.Remove(endpoint);
        }
        return project;
    }

    /// <summary>
    /// aspirate 9.1 не підтримує ресурси Aspire 13 типу annotated.string (URI-кодовані паролі MongoDB і RabbitMQ):
    /// у рядку підключення лишився б плейсхолдер замість пароля. Тому в режимі публікації рядки підключення
    /// MongoDB і RabbitMQ задаються з самого параметра-пароля (згенеровані паролі не містять символів, які
    /// потребують URI-кодування). aspirate кладе ConnectionStrings__* у Secret.
    /// </summary>
    public static IResourceBuilder<ProjectResource> WithMongoConnectionForKubernetes(this IResourceBuilder<ProjectResource> project,
        IResourceBuilder<MongoDBServerResource> mongo, string connectionName)
    {
        if (!project.ApplicationBuilder.ExecutionContext.IsPublishMode) return project;
        var endpoint = mongo.Resource.PrimaryEndpoint;
        return project.WithEnvironment($"ConnectionStrings__{connectionName}", ReferenceExpression.Create(
            $"mongodb://admin:{mongo.Resource.PasswordParameter!}@{endpoint.Property(EndpointProperty.Host)}:{endpoint.Property(EndpointProperty.Port)}/cinema_reviews?authSource=admin&authMechanism=SCRAM-SHA-256"));
    }

    /// <inheritdoc cref="WithMongoConnectionForKubernetes"/>
    public static IResourceBuilder<ProjectResource> WithRabbitMqConnectionForKubernetes(this IResourceBuilder<ProjectResource> project,
        IResourceBuilder<RabbitMQServerResource> rabbit)
    {
        if (!project.ApplicationBuilder.ExecutionContext.IsPublishMode) return project;
        var endpoint = rabbit.Resource.PrimaryEndpoint;
        return project.WithEnvironment($"ConnectionStrings__{rabbit.Resource.Name}", ReferenceExpression.Create(
            $"amqp://guest:{rabbit.Resource.PasswordParameter}@{endpoint.Property(EndpointProperty.Host)}:{endpoint.Property(EndpointProperty.Port)}"));
    }

    /// <summary>
    /// Authority IdentityServer: локально — фіксований http://localhost:5010 (той самий issuer для браузера, Postman і
    /// сервісів), у кластері — адреса Service identityserver (http://identityserver:8080). Issuer у токенах лишається
    /// IssuerUri з налаштувань IdentityServer, тож перевірка токенів не змінюється.
    /// </summary>
    public static IResourceBuilder<ProjectResource> WithIdentityServerAuthority(this IResourceBuilder<ProjectResource> project,
        IResourceBuilder<ProjectResource> identityServer, string localUrl) =>
        project.ApplicationBuilder.ExecutionContext.IsPublishMode
            ? project.WithEnvironment("IdentityServer__Authority", identityServer.GetEndpoint("http"))
            : project.WithEnvironment("IdentityServer__Authority", localUrl);

    /// <summary>
    /// Keycloak у кластері: у режимі публікації Aspire запускає «start» (production), якому потрібні TLS і hostname.
    /// Для навчального кластера — «start-dev» (HTTP, без суворої перевірки hostname), як і локально.
    /// </summary>
    public static IResourceBuilder<KeycloakResource> WithDevModeInKubernetes(this IResourceBuilder<KeycloakResource> keycloak)
    {
        if (!keycloak.ApplicationBuilder.ExecutionContext.IsPublishMode) return keycloak;
        return keycloak.WithArgs(context =>
        {
            context.Args.Clear();
            context.Args.Add("start-dev");
            context.Args.Add("--import-realm");
        });
    }
}
