// Оркестрація платформи «Кінотеатр» (.NET Aspire). Тут лише опис ресурсів і зв'язків між ними — без бізнес-логіки.
// Порядок запуску задається WaitFor: бази й брокер → мікросервіси → Aggregator → Gateway.
// Лаб. 10: ця ж модель публікується в Kubernetes: cd Platform.AppHost && aspirate generate && aspirate apply
// (маніфести — у aspirate-output). ForKubernetes / WithDevModeInKubernetes (KubernetesPublishExtensions.cs) діють лише
// в режимі публікації.
// Лаб. 07: кожен сервіс має WithHttpHealthCheck("/health") — Dashboard показує його стан (Healthy / Degraded /
// Unhealthy), а WaitFor чекає, поки залежність стане ЗДОРОВОЮ (усі її перевірки пройшли), а не лише запуститься.

var builder = DistributedApplication.CreateBuilder(args);

// ---------- Бази даних: Docker-контейнери з постійним сховищем ----------
// Пароль SQL Server — параметр-секрет (dotnet user-secrets або запит у Dashboard), не у коді й не в репозиторії.
var sqlPassword = builder.AddParameter("sql-password", secret: true);

var sql = builder.AddSqlServer("sql", sqlPassword)
                 .WithDataVolume("cinema-platform-sql-data")          // дані переживають перезапуск
                 .WithLifetime(ContainerLifetime.Persistent);

// Імена баз = імена рядків підключення, які сервіси вже читають (ConnectionStrings:<ім'я>)
var bookingDb = sql.AddDatabase("CinemaBookingDb", databaseName: "CinemaBooking");   // Лаб. 02 (Проєкт №1)
var catalogDb = sql.AddDatabase("CatalogDb", databaseName: "CinemaCatalog");         // Лаб. 03 (Проєкт №2)
var identityDb = sql.AddDatabase("IdentityDb");                                        // Лаб. 09: Auth Service (ASP.NET Identity)

var mongo = builder.AddMongoDB("mongo")
                   .WithDataVolume("cinema-platform-mongo-data")      // окремий том для MongoDB
                   .WithLifetime(ContainerLifetime.Persistent);
var reviewsDb = mongo.AddDatabase("ReviewsDb", databaseName: "cinema_reviews");      // Лаб. 04 (Проєкт №3)

// ---------- Лаб. 06: Redis — L2 дворівневого кешу сервісів і кеш агрегованих відповідей ----------
// Рядок підключення передається як ConnectionStrings:redis; том зберігає кеш між перезапусками.
var redis = builder.AddRedis("redis")
                   .WithDataVolume("cinema-platform-redis-data")
                   .WithLifetime(ContainerLifetime.Persistent);

// ---------- Лаб. 08: RabbitMQ — брокер повідомлень для подієвої взаємодії сервісів ----------
// Каталог публікує інтеграційні події в exchange catalog-events, Бронювання і Відгуки споживають їх зі своїх черг
// (топологію оголошують самі сервіси під час старту — Platform.EventBus/EventTopology).
// WithDataVolume: durable exchange / черги і persistent-повідомлення переживають перезапуск брокера.
// WithManagementPlugin: Management UI на http://localhost:15672 (exchanges, queues, bindings, DLQ, повідомлення).
// Користувач і пароль — параметри Aspire (згенерований messaging-password зберігається
// в user secrets AppHost, тож після перезапуску збігається з паролем, записаним у томі).
// Рядок підключення сервіси отримують як ConnectionStrings:messaging (WithReference) і читають через
// builder.AddRabbitMQClient("messaging").
var messaging = builder.AddRabbitMQ("messaging")
                       .WithDataVolume("cinema-platform-rabbitmq-data")
                       .WithManagementPlugin(port: 15672)
                       .WithLifetime(ContainerLifetime.Persistent);

// ---------- Лаб. 09: автентифікація і авторизація ----------
// Частина 1: секрет HS256 токенів Auth Service (спільний для Auth Service, Gateway і сервісів — вони перевіряють JWT
// локально) і пароль адміністратора Auth Service. Значення генеруються й зберігаються в user secrets AppHost.
var jwtSecret = builder.AddParameter("jwt-secret", new GenerateParameterDefault { MinLength = 64, Special = false }, secret: true, persist: true);
var authAdminPassword = builder.AddParameter("auth-admin-password", new GenerateParameterDefault { MinLength = 16, Special = false }, secret: true, persist: true);
// Частина 2: окремий SQL Server для IdentityServer — ізоляція даних безпеки від бізнес-мікросервісів
var identityServerDb = builder.AddSqlServer("identityserver-sql")
    .WithDataVolume("cinema-platform-identityserver-sql-data")
    .WithLifetime(ContainerLifetime.Persistent)
    .AddDatabase("IdentityServerDb");
var aggregatorClientSecret = builder.AddParameter("aggregator-client-secret", new GenerateParameterDefault { MinLength = 32, Special = false }, secret: true, persist: true);
const string IdentityServerUrl = "http://localhost:5010";   // фіксований порт: однаковий issuer для браузера, Postman і сервісів
var identityServer = builder.AddProject<Projects.Platform_IdentityServer>("identityserver")
    .WithEndpoint("http", e => e.IsProxied = false)                   // http://localhost:5010 (launchSettings)
    .WithReference(identityServerDb).WaitFor(identityServerDb)
    .WithEnvironment("IdentityServer__IssuerUri", IdentityServerUrl)
    .WithEnvironment("IdentityServer__AggregatorClientSecret", aggregatorClientSecret)
    .WithHttpHealthCheck("/health")
    .ForKubernetes();                                                 // Лаб. 10: лише рядки підключення / service discovery; без https у кластері
// Частина 3 (траєкторія Б): Keycloak через Aspire; том зберігає realm і користувачів між перезапусками.
// Realm DevRealmDrivers, Resource Servers, ролі, clients і користувачів створює Pulumi (infra/keycloak: pulumi up).
var keycloak = builder.AddKeycloak("keycloak", 8080)
    .WithDataVolume("cinema-platform-keycloak-data")
    .WithLifetime(ContainerLifetime.Persistent)
    .WithDevModeInKubernetes();                                       // Лаб. 10: start-dev і в кластері

var authApi = builder.AddProject<Projects.Auth_Api>("auth-api")
    .WithEndpoint("http", e => e.IsProxied = false)                   // http://localhost:5580
    .WithReference(identityDb).WaitFor(identityDb)
    .WithEnvironment("Jwt__SecretKey", jwtSecret)
    .WithEnvironment("Identity__AdminPassword", authAdminPassword)
    .WithHttpHealthCheck("/health")
    .ForKubernetes();                                                 // Лаб. 10: лише рядки підключення / service discovery; без https у кластері

// ---------- Мікросервіси (логічні імена = адреси для service discovery) ----------
// Лаб. 06: кожен сервіс слухає два порти Kestrel (appsettings.json сервісу): REST (HTTP/1.1) для Gateway
// і "grpc" — лише HTTP/2 без TLS для Aggregator. Ендпоінти без проксі Aspire, щоб порт у Dashboard
// збігався з портом Kestrel; Aggregator знаходить gRPC-ендпоінт за адресою http://_grpc.<сервіс>.
var booking = builder.AddProject<Projects.BookingService_Api>("booking-api")
    .WithEndpoint("http", e => e.IsProxied = false)
    .WithHttpEndpoint(port: 5181, name: "grpc", isProxied: false)
    .WithReference(bookingDb).WaitFor(bookingDb)
    .WithReference(redis).WaitFor(redis)
    .WithReference(messaging).WaitFor(messaging)                      // Лаб. 08: споживач подій Каталогу (booking.catalog-sync)
    .WithRabbitMqConnectionForKubernetes(messaging)                   // Лаб. 10: рядок підключення без annotated.string для aspirate
    .WithEnvironment("Database__ApplyScriptsOnStartup", "true")       // порожня база → скрипти db/p1
    .WithEnvironment("Jwt__SecretKey", jwtSecret)                     // Лаб. 09, Ч. 1: перевірка JWT Auth Service
    .WithIdentityServerAuthority(identityServer, IdentityServerUrl)  // Лаб. 09, Ч. 2: Authority IdentityServer
    .WithReference(keycloak).WaitFor(keycloak)                        // Лаб. 09, Ч. 3: AddKeycloakJwtBearer (realm DevRealmDrivers)
    .WithHttpHealthCheck("/health")                                  // Лаб. 07: SQL Server, схема, Redis (Degraded)
    .ForKubernetes();                                                 // Лаб. 10: лише рядки підключення / service discovery; без https у кластері

var catalog = builder.AddProject<Projects.CatalogService_Api>("catalog-api")
    .WithEndpoint("http", e => e.IsProxied = false)
    .WithHttpEndpoint(port: 5281, name: "grpc", isProxied: false)
    .WithReference(catalogDb).WaitFor(catalogDb)
    .WithReference(redis).WaitFor(redis)                              // дворівневий кеш каталогу (L2)
    .WithReference(messaging).WaitFor(messaging)                      // Лаб. 08: публікує події в catalog-events
    .WithRabbitMqConnectionForKubernetes(messaging)                   // Лаб. 10: рядок підключення без annotated.string для aspirate
    .WithEnvironment("Database__SeedOnStartup", "true")               // міграції EF Core і сідінг на старті
    .WithEnvironment("Jwt__SecretKey", jwtSecret)                     // Лаб. 09, Ч. 1: перевірка JWT Auth Service
    .WithIdentityServerAuthority(identityServer, IdentityServerUrl)  // Лаб. 09, Ч. 2: Authority IdentityServer
    .WithReference(keycloak).WaitFor(keycloak)                        // Лаб. 09, Ч. 3: AddKeycloakJwtBearer (realm DevRealmDrivers)
    .WithHttpHealthCheck("/health")                                  // Лаб. 07: SQL Server, міграції, Redis (Degraded)
    .ForKubernetes();                                                 // Лаб. 10: лише рядки підключення / service discovery; без https у кластері

var reviews = builder.AddProject<Projects.Reviews_WebApi>("reviews-api")
    .WithEndpoint("http", e => e.IsProxied = false)
    .WithHttpEndpoint(port: 5381, name: "grpc", isProxied: false)
    .WithReference(reviewsDb).WaitFor(reviewsDb)
    .WithReference(redis).WaitFor(redis)                              // індекси й сідінг на старті
    .WithReference(messaging).WaitFor(messaging)                      // Лаб. 08: споживач подій Каталогу (reviews.catalog-sync)
    .WithRabbitMqConnectionForKubernetes(messaging)                   // Лаб. 10: рядки підключення без annotated.string для aspirate
    .WithMongoConnectionForKubernetes(mongo, "ReviewsDb")
    .WithEnvironment("Jwt__SecretKey", jwtSecret)                     // Лаб. 09, Ч. 1: перевірка JWT Auth Service
    .WithIdentityServerAuthority(identityServer, IdentityServerUrl)  // Лаб. 09, Ч. 2: Authority IdentityServer
    .WithReference(keycloak).WaitFor(keycloak)                        // Лаб. 09, Ч. 3: AddKeycloakJwtBearer (realm DevRealmDrivers)
    .WithHttpHealthCheck("/health")                                  // Лаб. 07: MongoDB, індекси, Redis (Degraded)
    .ForKubernetes();                                                 // Лаб. 10: лише рядки підключення / service discovery; без https у кластері

// ---------- Aggregator: паралельно опитує три сервіси ----------
// Лаб. 09, Ч. 3: навчальний сервіс платежів (лише admin)
var payments = builder.AddProject<Projects.Payments_Api>("payments-api")
    .WithEndpoint("http", e => e.IsProxied = false)                   // http://localhost:5480
    .WithEnvironment("Jwt__SecretKey", jwtSecret)
    .WithIdentityServerAuthority(identityServer, IdentityServerUrl)
    .WithReference(keycloak).WaitFor(keycloak)
    .WithHttpHealthCheck("/health")
    .ForKubernetes();                                                 // Лаб. 10: лише рядки підключення / service discovery; без https у кластері

var aggregator = builder.AddProject<Projects.Platform_Aggregator>("aggregator")
    .WithReference(booking).WithReference(catalog).WithReference(reviews)
    .WithReference(redis).WaitFor(redis)                              // Лаб. 06: кеш агрегованих відповідей
    .WaitFor(booking).WaitFor(catalog).WaitFor(reviews)               // Лаб. 07: чекає, поки сервіси стануть Healthy
    .WithEnvironment("Jwt__SecretKey", jwtSecret)
    .WithIdentityServerAuthority(identityServer, IdentityServerUrl)
    .WithEnvironment("IdentityServer__ClientId", "aggregator_service")   // Лаб. 09, Ч. 2: Client Credentials Flow
    .WithEnvironment("IdentityServer__ClientSecret", aggregatorClientSecret)
    .WithReference(keycloak).WaitFor(identityServer)
    .WithHttpHealthCheck("/health")                                  // Лаб. 07: gRPC health трьох сервісів, Redis
    .ForKubernetes();                                                 // Лаб. 10: лише рядки підключення / service discovery; без https у кластері

// ---------- Gateway: єдина точка входу на фіксованому порту 5000 ----------
builder.AddProject<Projects.Platform_ApiGateway>("gateway")
    .WithHttpEndpoint(port: 5000, name: "public")
    .WithExternalHttpEndpoints()
    .WithReference(booking).WithReference(catalog).WithReference(reviews)
    .WithReference(aggregator)
    .WaitFor(aggregator)
    .WithReference(authApi).WithReference(payments)                   // Лаб. 09: маршрути /auth/**, /users/**, /api/payments/**
    .WithEnvironment("Jwt__SecretKey", jwtSecret)                     // Лаб. 09: Gateway валідує JWT до проксіювання
    .WithIdentityServerAuthority(identityServer, IdentityServerUrl)
    .WithReference(keycloak)
    .WithHttpHealthCheck("/health")                                  // Лаб. 07: процес Gateway (self)
    .ForKubernetes();                                                 // Лаб. 10: лише рядки підключення / service discovery; без https у кластері

builder.Build().Run();
