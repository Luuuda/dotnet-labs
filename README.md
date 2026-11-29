# Платформа «Кінотеатр» на .NET Aspire

Андрющенко Людмила, група 443-2.
Лабораторна робота № 5: мікросервісна платформа з YARP Gateway, Aggregator і OpenTelemetry.
Лабораторна робота № 6: gRPC-виклики та дворівневе кешування (Memory + Redis) — **розділ [7](#7-лаб-06-grpc-і-дворівневе-кешування)**.
Лабораторна робота № 7: резильєнтність (Polly), бізнес-метрики та health checks — **розділ [8](#8-лаб-07-резильєнтність-бізнес-метрики-та-health-checks)**.
Лабораторна робота № 8: подієва архітектура з RabbitMQ — **розділ [9](#9-лаб-08-подієва-архітектура-з-rabbitmq)**.

Кожна лабораторна робота лежить в окремій гілці від `main`: `lab-01` … `lab-08`. Гілка `lab-08` продовжує `lab-07`, `lab-07` — `lab-06`, а та — `lab-05`: три сервіси з попередніх лаб зібрано в одне рішення `Platform.slnx` і запущено разом через Aspire AppHost.

## 1. Предметна область

Мережевий кінотеатр. Глядачі переглядають афішу, бронюють і оплачують місця на сеанси, після перегляду пишуть відгуки. Контент-менеджери ведуть каталог фільмів, залів і розклад. Детальний опис контекстів і агрегатів — у [docs/lab01-README.md](docs/lab01-README.md).

| Сервіс (ресурс Aspire) | Лаба | Технології | База (рядок підключення) | Що вміє |
|---|---|---|---|---|
| `booking-api` — [Services/Booking](Services/Booking) | Лаб. 02 | ADO.NET + Dapper, N-шарова (Api/Bll/Dal/Domain) | SQL Server `CinemaBooking` (`CinemaBookingDb`) | клієнти, бронювання, оплата, локальна копія сеансів |
| `catalog-api` — [Services/Catalog](Services/Catalog) | Лаб. 03 | EF Core, N-шарова | SQL Server `CinemaCatalog` (`CatalogDb`) | фільми, жанри, зали, розклад сеансів |
| `reviews-api` — [Services/Reviews](Services/Reviews) | Лаб. 04 | MongoDB.Driver, Clean Architecture + MediatR | MongoDB `cinema_reviews` (`ReviewsDb`) | відгуки, коментарі, рейтинг фільму, обговорення |
| `aggregator` — [Platform.Aggregator](Platform.Aggregator) | Лаб. 05–06 | gRPC-клієнти (Лаб. 06), Task.WhenAll, Redis | — | композитні відповіді з трьох сервісів |
| `redis` | Лаб. 06 | Redis (контейнер Aspire, том) | `ConnectionStrings:redis` | L2 дворівневого кешу сервісів, кеш агрегованих відповідей |
| `messaging` | Лаб. 08 | RabbitMQ (контейнер Aspire, том, Management UI `http://localhost:15672`) | `ConnectionStrings:messaging` | інтеграційні події Каталогу → копії в Бронюванні й Відгуках |
| `gateway` — [Platform.ApiGateway](Platform.ApiGateway) | Лаб. 05 | YARP + service discovery | — | єдина точка входу `http://localhost:5000` |

## 2. Структура рішення

```
Platform.slnx
Platform.AppHost/          AppHost.cs — ресурси й зв'язки (бази, сервіси, Aggregator, Gateway)
  aspirate-output/         Лаб. 10: Kubernetes-маніфести всієї платформи, згенеровані aspirate (без секретів)
Platform.ServiceDefaults/  Extensions.cs — Serilog, OpenTelemetry, health checks (live / ready / startup), service discovery, resilience
                           CorrelationId.cs — middleware + DelegatingHandler для X-Correlation-Id
Platform.ApiGateway/       YARP: маршрути в appsettings.json, логування маршрутизації
Platform.Aggregator/       Clients/ (HTTP- і gRPC-клієнти), Services/ (агрегація, часткові відмови), Controllers/,
                           Resilience/ (політики стійкості), Metrics/, HealthChecks/ (Лаб. 07)
Platform.IdentityServer/   Лаб. 09, Duende IdentityServer (net10): Config.cs (API resources, scopes, 3 clients), HostingExtensions.cs,
                           SeedData.cs, Pages/ (Quickstart UI), Data/Migrations/ (PersistedGrantDb, ConfigurationDb, AspNetIdentity)
Platform.EventBus/         Лаб. 08, RabbitMQ: IntegrationEvent, IEventPublisher + RabbitMqEventPublisher, EventTopology (exchange, черги, DLX/DLQ),
                           IntegrationEventConsumer (ack / retry / DLQ), TracePropagation (W3C traceparent), метрики
Services/Booking/          BookingService.Api (Protos/, Grpc/, Metrics/, HealthChecks/, IntegrationEvents/) | Bll | Dal | Domain | Tests
Services/Catalog/          CatalogService.Api (Protos/, Grpc/, Metrics/, HealthChecks/, IntegrationEvents/) | Bll | Dal | Domain | Tests
Services/Auth/             Лаб. 09: Auth.Api (ASP.NET Identity + JWT: Controllers/, Data/, Services/, Migrations/) | Auth.Tests
Services/Payments/         Лаб. 09: Payments.Api (заглушка платежів; permissions лише admin)
infra/keycloak/            Лаб. 09: Pulumi-проєкт (C#) — realm DevRealmDrivers, Resource Servers, ролі, policies, clients, users
Services/Reviews/          Reviews.Domain | Application | Infrastructure | WebApi (Protos/, Grpc/, Metrics/, HealthChecks/, IntegrationEvents/) | Tests
db/p1  db/p2  db/p3        скрипти баз з Лаб. 01 (SQL Server ×2, MongoDB)
deploy/k8s/                Лаб. 10: власні маніфести (Deployment, ClusterIP Service, ConfigMap) і README з kubectl create secret
docs/                      ERD, приклади, скріни Лаб. 05, контрольні питання
```

### Що змінено в коді сервісів

Бізнес-логіка сервісів не змінювалася. Рядки підключення сервіси, як і раніше, читають через `GetConnectionString("<ім'я>")`, а резервні значення лишилися в `appsettings.json`; Aspire передає справжні змінними середовища `ConnectionStrings__<ім'я>`.

| Де | Що зроблено | Навіщо |
|---|---|---|
| `Program.cs` трьох сервісів | `builder.AddServiceDefaults()`, `app.UseCorrelationId()`, `app.MapDefaultEndpoints()`; прибрано власні `UseSerilog`, `UseSerilogRequestLogging` і middleware CorrelationId | інтеграція з платформою; власна конфігурація Serilog і CorrelationId дублювала ServiceDefaults |
| `appsettings*.json` сервісів | видалено секції `Serilog` | логування налаштовує ServiceDefaults |
| `*.Api` csproj | посилання на `Platform.ServiceDefaults` замість пакета Serilog | |
| `BookingService.Bll`, `CatalogService.Bll`, `Reviews.Application` | бізнес-логи з властивостями (`BookingId`, `Status`, `Amount`, `MovieId`, `ScreeningId`, `ReviewId`) і власні spans `ActivitySource` (`Cinema.Booking`, `Cinema.Catalog`, `Cinema.Reviews` — span на кожен запит MediatR) | вимога «логування бізнес-подій і власні spans» |
| Контролери (`*.Api/Controllers`, `Reviews.WebApi/Controllers`) | лог бізнес-події і теги (`booking.id`, `movie.id`, `review.id`) на span HTTP-запиту для операцій запису | те саме, на рівні API |
| `Reviews.Infrastructure/Persistence/MongoDbOptions` | гачок `ConfigureClientSettings`, через який `Program.cs` підписує `DiagnosticsActivityEventSubscriber` | MongoDB-spans у trace; клієнт Mongo створюється всередині Infrastructure, тож інакше підписатися неможливо |

Чутливі дані (email, телефон, номер картки) у логи й теги не пишуться.

## 3. Запуск платформи

Потрібно: .NET SDK 9 і 10, Docker Desktop (запущений).

```powershell
# один раз: пароль SQL Server — параметр-секрет AppHost (не зберігається в репозиторії)
dotnet user-secrets set "Parameters:sql-password" "<ваш-пароль>" --project Platform.AppHost
# пароль RabbitMQ (Parameters:messaging-password) Aspire генерує сам і зберігає в тих самих user secrets

dotnet build Platform.slnx
dotnet run --project Platform.AppHost --launch-profile http
```

Якщо секрет не задано, Dashboard сам попросить ввести пароль. Те саме робить `docs/lab05/scripts/start-platform.cmd`.

| Що | Адреса |
|---|---|
| Aspire Dashboard (ресурси, traces, structured logs, metrics) | http://localhost:15500 |
| **API Gateway — єдина точка входу** | **http://localhost:5000** (список маршрутів: `GET /`) |
| Swagger сервісів (напряму, для налагодження) | booking `:5180`, catalog `:5280`, reviews `:5380`, aggregator `:5400` |
| gRPC сервісів (лише HTTP/2, для Aggregator) | booking `:5181`, catalog `:5281`, reviews `:5381` |
| Auth Service (Лаб. 09) | http://localhost:5580/swagger (через Gateway: `/auth/**`, `/users/**`) |
| IdentityServer + Quickstart UI (Лаб. 09) | http://localhost:5010 (discovery: `/.well-known/openid-configuration`) |
| Keycloak Admin Console (Лаб. 09) | http://localhost:8080 — `admin`, пароль: user secret `Parameters:keycloak-password` |
| payments-api (Лаб. 09) | http://localhost:5480/swagger |
| RabbitMQ Management UI (Лаб. 08) | http://localhost:15672 — користувач `guest`, пароль: `dotnet user-secrets list --project Platform.AppHost` → `Parameters:messaging-password` |

Порядок старту задано `WaitFor`: контейнери SQL Server, MongoDB, Redis і RabbitMQ → `booking-api`, `catalog-api`, `reviews-api` → `aggregator` → `gateway`.

### Як розгортаються бази

AppHost піднімає два контейнери з постійними томами (`cinema-platform-sql-data`, `cinema-platform-mongo-data`, `ContainerLifetime.Persistent`), тож дані переживають перезапуск:

* `CinemaBooking` — `booking-api` на старті виконує скрипти з [db/p1](db/p1) (`schema.sql` → `procedures.sql` → `seed.sql`, вбудовані ресурси Dal, ідемпотентні);
* `CinemaCatalog` — `catalog-api` застосовує міграції EF Core і програмний сідінг;
* `cinema_reviews` — `reviews-api` створює індекси й засіває колекції (`IHostedService`).
* Лаб. 08: у базі CinemaBooking, створеній раніше, `booking-api` на старті доповнює схему пакетами `schema.sql` з позначкою «Лаб. 08 (оновлення схеми)» — таблиця `dbo.ProcessedEvents`, стовпці `PriceSyncedAt` / `TitleSyncedAt`; у `cinema_reviews` `reviews-api` створює TTL-індекс колекції `processedEvents`.

Окремо від Aspire бази можна розгорнути скриптом Лаб. 01: `db/deploy.ps1 -Tests` (або `db/run-deploy-tests.cmd`) — він піднімає `db/docker-compose.yml` і виконує `db/init.sql`, `db/p1/*`, `db/p2/*`, `db/p3/*`.

### Тести

```powershell
dotnet test Platform.slnx
```
Інтеграційні й API-тести з реальною БД пропускаються, якщо не задано змінні `CINEMA_TEST_DB`, `CATALOG_TEST_DB`, `REVIEWS_TEST_MONGO` (див. README сервісів). З базами Лаб. 01 (контейнери `cinema-mssql`, `cinema-mongo`) останній прогін: **151 з 151** (Booking 42, Catalog 49, Reviews 60). Лаб. 09: `Auth.Tests` — 31 модульний тест, БД не потрібна.

### Docker-образи

`Platform.ApiGateway/Dockerfile` і `Services/Catalog/CatalogService.Api/Dockerfile` збираються з кореня репозиторію (потрібні `Directory.Build.props` і `Platform.ServiceDefaults`):

```powershell
docker build -f Platform.ApiGateway/Dockerfile -t cinema-gateway .
docker build -f Services/Catalog/CatalogService.Api/Dockerfile -t cinema-catalog-api .
```

## 4. Маршрути Gateway

Маршрути описано в [Platform.ApiGateway/appsettings.json](Platform.ApiGateway/appsettings.json). Адреси кластерів — логічні імена ресурсів (`http://booking-api` тощо), їх розв'язує service discovery (`AddServiceDiscoveryDestinationResolver`).

| Шлях | Сервіс | Примітка |
|---|---|---|
| `/api/aggregator/{**catch-all}` | aggregator | окремий маршрут, `Order: 1` |
| `/api/movies/{movieId:int}/rating`, `/api/movies/{movieId:int}/title` | reviews-api | `Order: 1`, щоб не потрапити в загальний `/api/movies` |
| `/api/movies/**`, `/api/screenings/**`, `/api/genres/**`, `/api/halls/**` | catalog-api | `Order: 10` |
| `/api/products/**` | catalog-api (`/api/movies/**`) | Лаб. 10: товари платформи = фільми каталогу, перевірка `http://localhost:8080/api/products` у Kubernetes |
| `/api/bookings/**`, `/api/customers/**` | booking-api | |
| `/api/booking/screenings/**` | booking-api | transform → `/api/screenings/**` (локальна копія сеансів) |
| `/api/reviews/**`, `/api/discussions/**` | reviews-api | ліміт тіла запиту 256 КБ |
| `/auth/**` | auth-api | Лаб. 09, `AuthorizationPolicy: anonymous` (register, login, refresh …) |
| `/users/**` | auth-api | Лаб. 09, потрібен JWT |
| `/api/payments/**` | payments-api | Лаб. 09 |

Лаб. 09: усі маршрути, крім `/auth/**`, мають `AuthorizationPolicy: default` — без валідного JWT Gateway відповідає 401, не звертаючись до сервісу. Тому приклади `curl` нижче потребують заголовка `-H "Authorization: Bearer <token>"` (як отримати токен — розділ 10).

Gateway пише для кожного запиту лог маршрутизації (метод, шлях, маршрут, кластер, адреса, статус, тривалість, розмір), а якщо сервіс недоступний — Warning з помилкою YARP.

### Приклади

```bash
curl http://localhost:5000/api/movies?pageSize=3
curl http://localhost:5000/api/bookings/1
curl http://localhost:5000/api/movies/3/rating
curl -H "X-Correlation-Id: demo-1" -i http://localhost:5000/api/aggregator/bookings/1/full
curl http://localhost:5000/api/aggregator/movies/3/full

curl -X POST http://localhost:5000/api/bookings -H "Content-Type: application/json" \
     -d '{"customerId":"6f1c2a10-0000-4000-8000-000000000002","screeningId":2,"seats":[{"row":5,"seat":3}],"channel":"Web"}'
```

Кожна відповідь містить `X-Correlation-Id` (переданий клієнтом або згенерований Gateway) і `X-Trace-Id` (id trace в Dashboard).

## 5. Aggregator

| Ендпоінт | Що збирає |
|---|---|
| `GET /api/aggregator/bookings/{id}/full` | бронювання (booking) → паралельно живі дані сеансів (catalog) і локальні копії сеансів (booking) → паралельно фільми (catalog), рейтинг і топ-відгуки (reviews) |
| `GET /api/aggregator/movies/{movieId}/full` | фільм, найближчі сеанси, рейтинг і відгуки — 4 виклики в `Task.WhenAll` |

* (Лаб. 05; з Лаб. 06 основний транспорт — gRPC, див. [7.4](#74-aggregator-на-grpc)) Typed HttpClients з адресами `https+http://booking-api` тощо; `CancellationToken` передається до кожного виклику; `.Result`/`Task.WaitAll` не використовуються.
* Resilience: окрема політика для кожного клієнта відповідно до критичності сервісу — розділ [8.2](#82-resilience-у-aggregator).
* Кожен виклик логується з тривалістю (`"reviews-api" "рейтинг фільму 3" — відповідь за 97 мс`).
* **Часткові відмови:** якщо обов'язковий сервіс (booking для картки бронювання) недоступний — 503; якщо недоступний необов'язковий — відповідь 200 з наявними даними та списком `warnings`, без 500.
* Композитний DTO у camelCase, null-поля не серіалізуються.

Приклад повної відповіді: [docs/lab05/aggregate-booking.json](docs/lab05/aggregate-booking.json); часткової (reviews-api зупинено): [docs/lab05/aggregate-booking-partial.json](docs/lab05/aggregate-booking-partial.json).

## 6. Спостережуваність

* **Serilog** (у ServiceDefaults): збагачення `ServiceName`, `Environment`, `MachineName`, `ThreadId`, `FromLogContext`; рівні Debug у Development / Information в інших середовищах; консоль у `CompactJsonFormatter`; `writeToProviders: true`, тож ті самі логи йдуть через OpenTelemetry у Dashboard.
* **CorrelationId:** middleware бере `X-Correlation-Id` з запиту або генерує новий, кладе в `LogContext` і тег span; `CorrelationIdHandler` (DelegatingHandler) передає його далі у вихідні HTTP-запити.
* **OpenTelemetry:** ASP.NET Core, HttpClient, SqlClient, MongoDB (`DiagnosticsActivityEventSubscriber`), Runtime; власні джерела `Cinema.*`; експорт `UseOtlpExporter()` в Aspire Dashboard.

| Скрін | Що видно |
|---|---|
| ![Ресурси](docs/lab05/dashboard-resources.png) | усі ресурси в стані Running |
| ![Помилок немає](docs/lab05/check-errors-before-stop.png) | Structured logs з рівнем Error після чистого старту (без томів) і всього сценарію: жодного запису |
| ![Trace агрегувального запиту](docs/lab05/trace-aggregate-booking.png) | один trace: gateway → aggregator → booking/catalog/reviews → SQL і MongoDB; паралельні виклики перекриваються |
| ![Логи за CorrelationId](docs/lab05/logs-by-correlation-id.png) | Structured logs з фільтром `CorrelationId = demo-aggregate-booking`: записи всіх сервісів одного запиту |
| ![Часткова відповідь](docs/lab05/trace-partial-failure.png) | reviews-api зупинено: виклики до нього червоні, а запит усе одно 200 |
| ![Логи часткової відмови](docs/lab05/logs-partial-failure.png) | Warning «reviews-api недоступний…» і картка з 2 попередженнями |
| ![reviews-api зупинено](docs/lab05/dashboard-resources-reviews-stopped.png) | стан ресурсів під час демонстрації часткової відмови |

Сценарій, яким зроблено скріни, — [docs/lab05/scripts/demo.js](docs/lab05/scripts/demo.js), його вивід — [docs/lab05/demo-output.txt](docs/lab05/demo-output.txt).

## 7. Лаб. 06: gRPC і дворівневе кешування

### 7.1. Де що лежить

| Що | Де |
|---|---|
| Redis в AppHost: `AddRedis("redis").WithDataVolume(...)`, сервіси й Aggregator — `WithReference(redis).WaitFor(redis)` | [Platform.AppHost/AppHost.cs](Platform.AppHost/AppHost.cs) |
| Контракти gRPC (proto3, `package`, `csharp_namespace`) | [catalog.proto](Services/Catalog/CatalogService.Api/Protos/catalog.proto), [booking.proto](Services/Booking/BookingService.Api/Protos/booking.proto), [reviews.proto](Services/Reviews/Reviews.WebApi/Protos/reviews.proto) |
| gRPC-сервіси (адаптери над BLL / MediatR, RpcException з правильними кодами) | `Services/*/<Сервіс>.Api/Grpc/` (`CatalogGrpcService`, `BookingGrpcService`, `ReviewsGrpcService`) |
| `AddGrpc` + серверний interceptor логування, `MapGrpcService<T>()` | [ServiceDefaults/Grpc](Platform.ServiceDefaults/Grpc), `Program.cs` сервісів |
| `AddMemoryCache` зі `SizeLimit`, `AddRedisDistributedCache("redis")` | `Program.cs` сервісів |
| Дворівневий кеш L1 → L2 → БД, ключі, TTL, метрики, health check, прогрівання | `Caching/` у [CatalogService.Bll](Services/Catalog/CatalogService.Bll/Caching), [BookingService.Bll](Services/Booking/BookingService.Bll/Caching), [Reviews.Application](Services/Reviews/Reviews.Application/Caching) |
| Інвалідація при записі | `MovieService`, `ScreeningService` (Catalog.Bll), `BookingsService`, `ScreeningService` (Booking.Bll), команди `Reviews.Application/Reviews/Commands` |
| gRPC-клієнти Aggregator (`AddGrpcClient`, `GrpcServices="Client"`), паралельні виклики, часткові відмови, кеш агрегованих відповідей | [Platform.Aggregator](Platform.Aggregator) (`Program.cs`, `Clients/GrpcServiceSources.cs`, `Services/PartialResults.cs`, `Services/AggregateCache.cs`) |
| Meter-и кешу й gRPC у експорті OTLP | [ServiceDefaults/Extensions.cs](Platform.ServiceDefaults/Extensions.cs) (`CacheMeters`, `GrpcMeters`) |

### 7.2. Дворівневий кеш

```
GET /api/movies/3 ──► IMemoryCache (L1, процес) ──промах──► Redis (L2, спільний) ──промах──► SQL Server
                          ▲  заповнюється на зворотному шляху  ◄──────────────────────────────┘
```

* **Cache-aside**: `ITwoLevelCache.GetOrCreateAsync(key, policy, factory)`; REST-контролер і gRPC-сервіс викликають той самий BLL, тож кеш спільний для обох протоколів. У Reviews кешування зроблено `CachingBehavior` у pipeline MediatR для запитів `ICacheableQuery`.
* **Ключі** з префіксом сервісу: `catalog:movie:{id}`, `catalog:screening:{id}`, `catalog:genres`, `booking:screening:{id}`, `booking:booking:{id}`, `reviews:movie:{id}:rating`, `reviews:review:{id}`. Списки з фільтрами — через ключ-версію: `catalog:movies:list:v{версія}:{хеш параметрів}`.
* **L1** (`IMemoryCache`): `SizeLimit` (1 одиниця = 1 КБ JSON), `CompactionPercentage = 0.2`, пріоритети (довідники — High, списки — Low), sliding + absolute expiration. **L2** (Redis): DTO у JSON (System.Text.Json), absolute TTL. **L1 завжди коротший за L2**:

  | Політика | L1 | L2 | Дані |
  |---|---|---|---|
  | reference | 10 хв | 1 год | жанри, зали, копії сеансів у booking |
  | card | 45 с sliding / 2 хв | 10 хв | картка фільму, сеанс |
  | rating | 30 с sliding / 1 хв | 5 хв | рейтинг фільму (aggregation pipeline) |
  | list | 30 с | 2 хв | сторінки списків |
  | personal | 10 с | 30 с | картка бронювання (email, телефон — лише короткий TTL) |
* **Інвалідація** синхронно після `SaveChanges` / коміту: картка + версія списків; причина в лозі (`Cache invalidated ["catalog:movie:3"], reason MovieUpdated`) і в метриці `cache.invalidations`.
* **Збій Redis** не ламає запит: помилка → Warning, `cache.errors`, запит іде в БД, L2 пропускається 30 с (щоб не чекати тайм-аут на кожному запиті). Тайм-аути клієнта Redis — 1–2 с.
* **Прогрівання**: `CacheWarmupService` (BackgroundService) завантажує жанри, зали й першу сторінку афіші на старті й раз на 10 хв; `DistributedCacheWarmup` відкриває з'єднання з Redis під час старту сервісу.
* **Статистика L1** — у `/health` (`catalog-cache`, `booking-cache`, `reviews-cache`: записи, розмір, попадання, промахи, hit ratio).
* **Порівняння з HybridCache** (`Microsoft.Extensions.Caching.Hybrid`): робить те саме L1 + L2 і додатково захищає від одночасного перерахунку одного ключа (stampede) та підтримує теги для інвалідації груп. Ручна реалізація тут — щоб явно показати кроки й мати власні метрики L1/L2; ключ-версія замінює теги.

### 7.3. gRPC

* Сервіси слухають **два порти Kestrel** (`appsettings.json` → `Kestrel:Endpoints`): REST — HTTP/1.1 для Gateway, gRPC — лише `Http2` (h2c без TLS). В AppHost це іменований ендпоінт `grpc`; Aggregator звертається за адресою `http://_grpc.<сервіс>` (service discovery вибирає саме його).
* Методи для Aggregator — насамперед читання, зокрема пакетні (`GetMoviesByIds`, `GetScreeningsByIds`, `GetRatingsForMovies`). Гроші — `Money { units, nanos }`, час — `google.protobuf.Timestamp`, необов'язкові поля — `optional`.
* Валідація входу (`Id <= 0` → `InvalidArgument`), доменні винятки → `NotFound` / `FailedPrecondition`, решта → `Internal` з логом. Перевірено тестами `GrpcServiceTests` і запитом до неіснуючого фільму (Aggregator отримує `NOT_FOUND` і повертає 404).
* Серверний interceptor логує метод, peer, статус, тривалість і CorrelationId структурованими властивостями; помилки — Warning / Error зі статусом.
* Тест `Changing_field_number_on_one_side_breaks_reading`: «клієнт» із `title = 20` замість `2` перестає читати назву фільму (перевірка «змініть номер поля лише на сервері»).

### 7.4. Aggregator на gRPC

* `AddGrpcClient<…GrpcClient>` для кожного сервісу (+ клієнтський interceptor). Клієнти створює та сама фабрика HttpClient, тож діють service discovery, resilience і `CorrelationIdHandler` з ServiceDefaults — `X-Correlation-Id` іде в метадані кожного gRPC-виклику.
* Незалежні виклики — `Task.WhenAll`; `CancellationToken` і дедлайн 3 с у кожному виклику; `RpcException` `Unavailable` / `DeadlineExceeded` → попередження у `warnings`, а не 500.
* Кеш агрегованих відповідей у Redis: `aggregator:booking:{id}:full`, `aggregator:movie:{id}:full`, TTL 30–45 с (коротший за кеші сервісів), перевірка **до** gRPC-викликів, часткові відповіді не кешуються. Заголовок відповіді `X-Cache: HIT | MISS`; `Cache-Control: no-cache` — зібрати заново.
* HTTP-клієнти Лаб. 05 лишилися для порівняння: `?transport=http`.
* Новий ендпоінт **афіші** `GET /api/aggregator/movies/board?ids=1,2,3` — кілька фільмів з рейтингами двома пакетними gRPC-викликами.

```bash
curl -H "X-Correlation-Id: demo-grpc" -i http://localhost:5000/api/aggregator/bookings/1/full       # gRPC + кеш Redis
curl -H "Cache-Control: no-cache" "http://localhost:5000/api/aggregator/bookings/1/full?transport=http"   # HTTP (Лаб. 05)
curl "http://localhost:5000/api/aggregator/movies/board?ids=1,2,3,4,5,6,7"
```

### 7.5. Перевірки «Перед здачею» і скріни

Сценарій — [docs/lab06/scripts/demo.js](docs/lab06/scripts/demo.js), вивід — [docs/lab06/demo-output.txt](docs/lab06/demo-output.txt).

| Перевірка | Результат | Скрін |
|---|---|---|
| Двічі поспіль той самий фільм | 1-й запит 350 мс з SQL-span; 2-й — 16 мс, лише `cache get card` (hit-L1), **SQL-span немає** | [перший](docs/lab06/trace-movie-first-sql.png), [повторний](docs/lab06/trace-movie-repeat-no-sql.png) |
| PUT фільму → GET | GET одразу повертає новий опис; у логах `Cache invalidated … reason MovieUpdated` | [логи](docs/lab06/logs-cache-invalidation.png) |
| Зупинено Redis | `GET /api/movies/2` — 200 за 1,6 с (Warning «Redis недоступний… працюю з L1 і БД»), наступні — 8 мс; Aggregator — 200 | [логи](docs/lab06/logs-redis-down.png) |
| Агрегувальний запит через gRPC | один trace: gateway → aggregator → gRPC-spans клієнта (`HTTP POST`) і сервера (`POST /cinema.*.v1.*Grpc/*`) → кеш / SQL / MongoDB | [trace](docs/lab06/trace-aggregate-grpc.png) |
| CorrelationId у метаданих gRPC | один CorrelationId у логах gateway, aggregator і трьох сервісів, у тому числі в записах interceptor-а | [логи](docs/lab06/logs-grpc-correlation-id.png) |
| Метрики кешу | `cache.hits` / `cache.misses` з тегами `cache.level` (L1, L2) і `cache.policy` | [hits](docs/lab06/metrics-cache-hits.png), [misses](docs/lab06/metrics-cache-misses.png) |
| Зупинено catalog-api | 200 з даними booking і reviews та двома `warnings` | [JSON](docs/lab06/aggregate-partial-catalog-down.json), [trace](docs/lab06/trace-partial-catalog-down.png) |
| Кеш агрегованої відповіді | 1-й запит MISS 23 мс, 2-й HIT 7 мс без викликів сервісів | [trace](docs/lab06/trace-aggregate-cache-hit.png) |
| Ресурси | усі Running, у сервісів по два ендпоінти (REST і gRPC) | [ресурси](docs/lab06/dashboard-resources.png) |

### 7.6. Порівняння затримок HTTP (Лаб. 05) і gRPC (Лаб. 06)

Через Gateway, кеш Aggregator вимкнено (`Cache-Control: no-cache`), кеші сервісів прогріті, по 40 запитів на транспорт по черзі, мс ([JSON](docs/lab06/latency-http-vs-grpc.json)):

| Сценарій | Викликів сервісів (HTTP / gRPC) | HTTP mean / median / p95 | gRPC mean / median / p95 |
|---|---|---|---|
| Афіша з 7 фільмів (`movies/board`) | 14 / **2** | 8,4 / 7,8 / 11,3 | **7,8 / 7,0 / 8,1** |
| Картка бронювання | 6 / 6 | 11,0 / 10,6 / 18,2 | 13,0 / 12,3 / 18,1 |
| Картка фільму | 4 / 4 | 6,9 / 7,0 / 8,7 | 7,3 / 7,3 / 8,9 |
| 16 паралельних клієнтів, картка бронювання | | 28,7 / 27,2 / 45,2 (548 RPS) | 35,4 / 34,7 / 50,4 (447 RPS) |

Traces: [афіша gRPC](docs/lab06/trace-board-grpc.png) (2 виклики) проти [афіші HTTP](docs/lab06/trace-board-http.png) (14 викликів); [картка gRPC](docs/lab06/trace-aggregate-grpc.png) проти [картки HTTP](docs/lab06/trace-aggregate-http.png).

**Висновок.** gRPC швидший там, де контракт дозволяє зменшити кількість викликів: афіша — на 7 % за середнім і на 28 % за p95, бо 14 HTTP-запитів замінено двома пакетними RPC. Для карток з однаковою кількістю викликів на одній машині (loopback, мікросекундні мережеві затримки, відповіді по 1–2 КБ, дані вже в кеші) gRPC на 0,4–2 мс повільніший, а під паралельним навантаженням дає на 18 % менше RPS. Причина: накладні витрати HTTP/2 (потоки, flow control, HPACK) і gRPC-конвеєра на кожен виклик більші за виграш від protobuf на таких малих повідомленнях. Переваги gRPC ростуть із реальною мережевою затримкою між машинами (одне постійне з'єднання, без нових TCP-рукостискань), з великими відповідями (бінарний формат компактніший за JSON) і з пакетними та streaming-методами. Перший запит після старту повільніший на обох транспортах ([холодний trace gRPC](docs/lab06/trace-aggregate-grpc-cold.png)): відкриваються з'єднання HTTP/2 і Redis.

### 7.7. Тести

`dotnet test Platform.slnx` — 127 тестів, усі проходять (з базами Лаб. 01). Нові для Лаб. 06: `TwoLevelCacheTests` (L1-hit без БД, L2-hit заповнює L1, інвалідація, збій Redis, «не знайдено» не кешується, версії списків, L1 < L2), `GrpcServiceTests` (NotFound / InvalidArgument, Money і Timestamp, зміна номера поля), `CachingTests` для Reviews (CachingBehavior, інвалідація рейтингу).

Відповіді на контрольні питання — [docs/lab06-control-questions.md](docs/lab06-control-questions.md).

## 8. Лаб. 07: резильєнтність, бізнес-метрики та health checks

### 8.1. Де що лежить

| Що | Де |
|---|---|
| Standard Resilience Handler для всіх HttpClient і gRPC-клієнтів (`ConfigureHttpClientDefaults`), Meter-и бізнес-метрик і `Polly`, liveness / readiness endpoints | [Platform.ServiceDefaults/Extensions.cs](Platform.ServiceDefaults/Extensions.cs), [HealthResponseWriter.cs](Platform.ServiceDefaults/HealthResponseWriter.cs) |
| Клієнти Aggregator: `RemoveAllResilienceHandlers()` → `AddStandardResilienceHandler()` з політикою сервісу; gRPC — `ConfigureChannel(ServiceConfig з RetryPolicy)` | [Platform.Aggregator/Program.cs](Platform.Aggregator/Program.cs) |
| Параметри політик (retry, circuit breaker, таймаути), логування `OnOpened` / `OnHalfOpened` / `OnClosed` і `OnRetry`, gRPC `RetryPolicy` | [Platform.Aggregator/Resilience/ServicePolicies.cs](Platform.Aggregator/Resilience/ServicePolicies.cs) |
| Graceful degradation Redis | `TryL2Async` у `Caching/TwoLevelCache.cs` ([Catalog](Services/Catalog/CatalogService.Bll/Caching/TwoLevelCache.cs), [Booking](Services/Booking/BookingService.Bll/Caching/TwoLevelCache.cs), [Reviews](Services/Reviews/Reviews.Application/Caching/TwoLevelCache.cs)), [Aggregator/Services/AggregateCache.cs](Platform.Aggregator/Services/AggregateCache.cs); `BacklogPolicy.FailFast` у `Program.cs` |
| Класи бізнес-метрик (Counter, Histogram, ObservableGauge) | [BookingService.Api/Metrics](Services/Booking/BookingService.Api/Metrics), [CatalogService.Api/Metrics](Services/Catalog/CatalogService.Api/Metrics), [Reviews.WebApi/Metrics](Services/Reviews/Reviews.WebApi/Metrics), [Platform.Aggregator/Metrics](Platform.Aggregator/Metrics) |
| Health checks SQL Server / MongoDB / Redis (Degraded), gRPC Health Checking Protocol | `Program.cs` сервісів + власні перевірки в `<Сервіс>.Api/HealthChecks/` ([Booking](Services/Booking/BookingService.Api/HealthChecks), [Catalog](Services/Catalog/CatalogService.Api/HealthChecks), [Reviews](Services/Reviews/Reviews.WebApi/HealthChecks)) |
| Перевірка gRPC-залежностей Aggregator (`Health.HealthClient`, дедлайн 2 с) | [Platform.Aggregator/HealthChecks/GrpcDependencyHealthCheck.cs](Platform.Aggregator/HealthChecks/GrpcDependencyHealthCheck.cs) |
| `WithHttpHealthCheck("/health")` для кожного сервісу | [Platform.AppHost/AppHost.cs](Platform.AppHost/AppHost.cs) |

### 8.2. Resilience у Aggregator

**Standard Resilience Handler** (пакет `Microsoft.Extensions.Http.Resilience` на основі Polly) підключено один раз у `ConfigureHttpClientDefaults` — він діє для кожного `HttpClient` і кожного gRPC-клієнта, бо їх створює та сама фабрика. П'ять стратегій від зовнішньої до внутрішньої: rate limiter → загальний таймаут → retry → circuit breaker → таймаут спроби. Сервіси (booking, catalog, reviews) працюють зі значеннями за замовчуванням.

Aggregator залежить від трьох сервісів різної критичності, тому для **кожного** його клієнта стандартний обробник спершу прибирається (`RemoveAllResilienceHandlers()`), а потім додається власний (`AddStandardResilienceHandler()` + `ApplyPolicy(...)`). Другий `AddStandardResilienceHandler()` поверх обробника з ServiceDefaults нашарував би повтори (3 × 3 спроби) і таймаути.

| Параметр | **catalog-api** (критичний) | **booking-api** (обов'язковий) | **reviews-api** (некритичний) | За замовчуванням |
|---|---|---|---|---|
| Retry: повторів, затримка | **4**, 200 мс, exponential + jitter | 3, 200 мс, exponential + jitter | **1**, 100 мс, exponential + jitter | 3, 2 с |
| Повтор POST/PUT/DELETE (HTTP-клієнти) | ні (`DisableForUnsafeHttpMethods`) | ні | ні | так |
| HTTP-повтор gRPC-клієнта | лише таймаут спроби | лише таймаут спроби | лише таймаут спроби | — |
| Таймаут спроби | 2 с | 2 с | **1 с** | 10 с |
| Загальний таймаут | 15 с (≥ 5 × 2 с + 3 с затримок) | 10 с (≥ 4 × 2 с + 1,4 с) | **3 с** (≥ 2 × 1 с + 0,1 с) | 30 с |
| Circuit breaker: FailureRatio | **0,3** (чутливий) | 0,5 | **0,7** (толерантний) | 0,1 |
| MinimumThroughput | 4 | 6 | 8 | 100 |
| SamplingDuration (≥ 2 × таймаут спроби) | 20 с | 20 с | 10 с | 30 с |
| BreakDuration | 10 с | 15 с | 15 с | 5 с |
| gRPC `RetryPolicy`: MaxAttempts, backoff | 4, 0,2 → 1 с | 3, 0,2 → 1 с | 2, 0,1 → 0,5 с | — |

**Чому такі значення:**
* **catalog-api** — без фільму й сеансу картку не зібрати, тому сервіс критичний: більше повторів, щоб пережити короткий перезапуск, і найчутливіший breaker (30 % збоїв), щоб не засипати запитами сервіс, який уже падає. Короткий BreakDuration (10 с) — щоб швидше повернути критичні дані.
* **booking-api** — обов'язковий для картки бронювання (без нього Aggregator повертає 503), але не потрібен для сторінки фільму й афіші; середні значення.
* **reviews-api** — рейтинг і відгуки необов'язкові: Aggregator і без них поверне сторінку з `warnings` (Лаб. 05). Тому один повтор і таймаут спроби 1 с: користувач отримує часткову відповідь за ~2 с, а не чекає 30 с. Breaker толерантний (70 %), але при повній недоступності розмикається після 8 невдалих спроб — далі виклики відхиляються миттєво.
* **MinimumThroughput** зменшено з 100 до 4–8: на навчальному стенді за 10–20 с стільки запитів не набирається, і breaker ніколи б не спрацював.
* **SamplingDuration ≥ 2 × AttemptTimeout** — інакше валідація `HttpStandardResilienceOptions` не пропустить налаштування на старті; **загальний таймаут більший за суму всіх спроб і затримок**, інакше повтори не встигли б виконатися.
* Повтори лише для ідемпотентних операцій: Aggregator лише читає (GET і gRPC-методи читання), а `DisableForUnsafeHttpMethods()` на HTTP-клієнтах не дає повторити POST / PUT / DELETE (наприклад, створення бронювання), якщо сервер відповів помилкою.

**gRPC.** gRPC повертає `Unavailable` / `DeadlineExceeded` як статус у трейлерах відповіді з HTTP 200, тому HTTP-обробник їх не бачить і не повторює. Повтори за gRPC-статусами робить вбудована `RetryPolicy` каналу (`ConfigureChannel(channel => channel.ServiceConfig = …)`, коди `Unavailable` і `ResourceExhausted`; з'єднання, яке відхилив сервер, gRPC-клієнт теж перетворює на `Unavailable`). Щоб повтори двох рівнів не множилися (2 × 2), кожен тип збою повторює рівно один рівень: HTTP-обробник gRPC-клієнта повторює **лише таймаут спроби** (`TimeoutRejectedException` від Polly gRPC отримує як `Internal` і сам не повторює), решту — `RetryPolicy` каналу. Усі RPC, які викликає Aggregator, — читання, тож повтор безпечний. Загальний час обмежує дедлайн виклику 3 с (Лаб. 06).

Перевірено на логах: `DisableForUnsafeHttpMethods()` вимикає повтор, лише коли сервер повернув HTTP-відповідь; якщо спроба закінчилася винятком (таймаут, обрив з'єднання), повтор відбувається навіть для POST. Тому для gRPC-клієнтів, де кожен виклик — POST, умову повтору (`ShouldHandle`) задано явно.

**Логування й метрики.** `OnRetry` (Warning: номер спроби, затримка, причина), `OnOpened` (Error, BreakDuration і причина), `OnHalfOpened` (Warning), `OnClosed` (Information) — категорія `Platform.Aggregator.Resilience`, з CorrelationId і TraceId запиту. Власні логи Polly (категорія `Polly`, рівень Information) і Meter `Polly` (`resilience.polly.strategy.events` з тегами `event.name`, `pipeline.name`; `resilience.polly.pipeline.duration`; `resilience.polly.strategy.attempt.duration`) підключено в ServiceDefaults. `pipeline.name` = `<клієнт>-standard`, наприклад `ReviewsClient-standard`, `CatalogGrpcClient-standard`.

### 8.3. Graceful degradation Redis

* Кожна операція з Redis у `TwoLevelCache` (L2) і `AggregateCache` — у `try/catch`: збій логується Warning («Redis недоступний… працюю з L1 і БД»), лічильник `cache.errors`, запит іде в базу. Після збою L2 пропускається 30 с, щоб не платити тайм-аут на кожному запиті.
* `BacklogPolicy.FailFast` у налаштуваннях клієнта Redis: коли з'єднання немає, команда падає одразу, а не чекає 1 с у черзі. Без цього reviews-api з 1-секундним таймаутом спроби в Aggregator не встигав би відповісти, поки Redis лежить.
* Перепідключення `ConnectionMultiplexer` робить Aspire-інтеграція (`AbortOnConnectFail = false`).
* Перевірка: Redis зупинено → `GET /api/movies/2` 200 за 42 мс, картка бронювання 200 за 0,3 с (з бази, без кешу), `/health/ready` усіх сервісів — 200 `Degraded`.

### 8.4. Бізнес-метрики

Кожен сервіс має клас метрик у `<Сервіс>.Api/Metrics/`: Meter створюється через `IMeterFactory`, назва Meter = назва сервісу (`BookingService.Api`, `CatalogService.Api`, `Reviews.WebApi`, `Platform.Aggregator`), клас — Singleton. Усі Meter-и й `Polly` підключено в ServiceDefaults (`AddMeter(BusinessMeters)`, `AddMeter("Polly")`).

| Сервіс | Counter | Histogram (мс, усі виконання) | ObservableGauge |
|---|---|---|---|
| booking-api | `bookings.created` (`booking.status`, `booking.channel`), `bookings.confirmed`, `bookings.paid` (`payment.provider`), `bookings.issued`, `bookings.cancelled` | `bookings.operation.duration` (`booking.operation`, `operation.result`) | `bookings.current` (`booking.status`), `bookings.awaiting_validation`, `bookings.awaiting_payment` |
| catalog-api | `movies.created`, `movies.updated` (`movie.change`), `movies.deleted`, `screenings.scheduled` / `screenings.price_changed` (`screening.format`), `screenings.cancelled` | `catalog.operation.duration` | `catalog.screenings.upcoming`, `catalog.movies.active`, `catalog.cache.entries` |
| reviews-api | `reviews.created` (`review.rating` 1–5), `reviews.updated`, `reviews.deleted`, `reviews.comments.added`, `discussions.created`, `discussions.closed` | `reviews.operation.duration` | `reviews.total`, `discussions.open` |
| aggregator | `aggregator.responses` (`aggregator.endpoint`, `aggregator.transport`, `aggregator.result`, `cache.result`), `aggregator.partial_responses` | `aggregator.request.duration` | — |

* Лічильник збільшується одразу після успішної операції; тривалість записується `MeasureAsync` для **всіх** виконань, включно з невдалими (`operation.result = failure` для 404, 409, 400).
* Gauge читає знімок (оновлюється фоновим сервісом раз на 15–30 с), тож під час збору метрик немає запитів до БД.
* **Кардинальність:** теги лише з малою кількістю значень і однаковими назвами в усіх сервісах — `operation.result` (success / failure), статус (6 значень), канал (3), провайдер оплати (4), формат сеансу (4), оцінка (5). Id бронювань, клієнтів, фільмів і запитів у теги не потрапляють: кожна комбінація значень тегів — окремий часовий ряд.

**Нормальні діапазони** (на стенді): `bookings.operation.duration` для create / confirm / pay — 15–60 мс, понад 200 мс — привід дивитися trace; `resilience.polly.strategy.events{event.name=OnRetry}` за нормальної роботи — 0, серія `OnCircuitOpened` вказує на проблему в сервісі, до якого звертаються; `aggregator.partial_responses` — 0.

### 8.5. Health checks

| Endpoint | Перевірки (тег) | Призначення |
|---|---|---|
| `/health/live` | лише `self` (тег `live`), < 5 мс | liveness: процес живий; збій → перезапуск |
| `/health/ready` | тег `ready`: база, власна перевірка схеми / міграцій / індексів, Redis, gRPC-залежності (Aggregator) | readiness: можна приймати трафік; збій → виключення з балансування |
| `/health/startup` | тег `startup`: схема / міграції / індекси | для сервісів із повільним стартом (Kubernetes, Лаб. 10) |
| `/health` | усі перевірки | його опитує Aspire (`WithHttpHealthCheck`) |

* Відповіді — JSON з деталями кожної перевірки: статус, опис, теги, тривалість, текст помилки, дані. Healthy / Degraded → 200, Unhealthy → 503.
* Endpoints публікуються **в усіх середовищах**, а не лише в Development, як у шаблоні: їх використають probes Kubernetes у Лаб. 10. Секретів відповіді не містять.
* **SQL Server** (`AspNetCore.HealthChecks.SqlServer`): `AddSqlServer(…, healthQuery: "SELECT 1;", name: "booking-db" / "catalog-db", tags: ["database", "sql", "ready"], timeout: 5 с)`; з'єднання перевірки має Connect Timeout 3 с, щоб недоступна база давала Unhealthy за 3 с, а не за 15.
* **MongoDB** (`AspNetCore.HealthChecks.MongoDb`): `AddMongoDb(…, name: "reviews-db", tags: ["database", "mongodb", "ready"], timeout: 5 с)` — ping.
* **Redis** (`AspNetCore.HealthChecks.Redis`): `AddRedis(…, name: "redis-cache", failureStatus: HealthStatus.Degraded, timeout: 3 с)` — PING через той самий `IConnectionMultiplexer`. Кеш необов'язковий, тому його недоступність робить сервіс Degraded, а не Unhealthy. Вбудовану перевірку Aspire-інтеграції Redis вимкнено (`DisableHealthChecks = true`), бо вона давала б Unhealthy.
* **Власні перевірки** (`<Сервіс>.Api/HealthChecks/`): `BookingSchemaHealthCheck` — у базі є таблиці й процедури Лаб. 01; `CatalogMigrationsHealthCheck` — усі міграції EF Core застосовано; `MongoIndexesHealthCheck` — створено індекси Лаб. 04 (унікальний `ux_author_movie`).
* **gRPC Health Checking Protocol**: у кожному сервісі `AddGrpcHealthChecks()` (сервіс `""` відповідає за перевірками з тегом `ready`, без кешу результатів) і `MapGrpcHealthChecksService()`. В Aggregator `GrpcDependencyHealthCheck` викликає `Health.HealthClient.CheckAsync` з дедлайном 2 с; `RpcException` → збій зі статусом реєстрації, Warning у лозі. Клієнти Health — без resilience-обробників: перевірка показує стан «тут і зараз». Статус збою відповідає критичності: booking-api, catalog-api — Unhealthy, reviews-api — Degraded.
* **AppHost:** `WithHttpHealthCheck("/health")` для booking-api, catalog-api, reviews-api, aggregator і gateway. Dashboard показує стан ресурсу, а `WaitFor` чекає, поки залежність стане здоровою (Aggregator стартує, коли три сервіси Healthy).

### 8.6. Перевірки «Перед здачею» і скріни

Сценарій — [docs/lab07/scripts/demo.js](docs/lab07/scripts/demo.js) (reviews-api зупиняється й запускається кнопками Dashboard), вивід — [docs/lab07/demo-output.txt](docs/lab07/demo-output.txt), хронологія збою reviews-api — [docs/lab07/reviews-down-timeline.json](docs/lab07/reviews-down-timeline.json).

| Перевірка | Результат | Скріни |
|---|---|---|
| Зупинено reviews-api | перші 2 запити (HTTP і gRPC): по дві спроби з таймаутом 1 с → 200 за ~2,2 с з двома `warnings`; у логах `OnRetry` | [логи HTTP](docs/lab07/logs-retry-http.png), [логи gRPC](docs/lab07/logs-retry-grpc.png), [trace HTTP](docs/lab07/trace-retry-http.png), [trace gRPC](docs/lab07/trace-retry-grpc.png) |
| Серія збоїв | після 8 невдалих спроб `OnCircuitOpened` (Error); наступні запити — 200 з `warnings` за **10–20 мс**, без звернення до reviews-api | [логи OnCircuitOpened](docs/lab07/logs-circuit-opened-http.png), [fast-fail](docs/lab07/logs-circuit-open-fast-fail.png), [trace](docs/lab07/trace-circuit-open-fast-fail.png) |
| Після BreakDuration | reviews-api знову запущено; пробний запит (`OnCircuitHalfOpened`) успішний → `OnCircuitClosed`; далі повна відповідь без `warnings` | [логи](docs/lab07/logs-circuit-closed.png) |
| Метрика Polly | `resilience.polly.strategy.events` з фільтром `event.name` | [OnRetry](docs/lab07/metrics-polly-onretry.png), [OnCircuitOpened](docs/lab07/metrics-polly-oncircuitopened.png), [retry + переходи ланцюга](docs/lab07/metrics-polly-retry-and-circuit.png), [усі події](docs/lab07/metrics-polly-strategy-events.png), [pipeline.duration](docs/lab07/metrics-polly-pipeline-duration.png), [attempt.duration](docs/lab07/metrics-polly-attempt-duration.png) |
| Зупинено Redis | сервіси відповідають (42 мс фільм, 0,3 с картка бронювання з БД); `/health/ready` → 200 `Degraded` (`redis-cache: Degraded`) | [/health/ready](docs/lab07/health-ready-redis-degraded.png), [JSON](docs/lab07/health-ready-catalog-redis-degraded.json), [логи](docs/lab07/logs-redis-down-fallback.png) |
| Зупинено SQL Server | booking-api: `/health/live` → **200**, `/health/ready` → **503** (`booking-db`, `booking-db-schema` Unhealthy) за 3 с; Aggregator `/health/ready` → 503 (booking-api, catalog-api NOT_SERVING через gRPC health) | [ready](docs/lab07/health-ready-sql-down.png), [live](docs/lab07/health-live-sql-down.png), [JSON](docs/lab07/health-sql-down-booking.json), [Resources](docs/lab07/dashboard-resources-sql-down.png) |
| Кілька бронювань | `bookings.created` зростає, фільтр за `booking.status` і `booking.channel`; `bookings.operation.duration` — розподіл, у тому числі `failure` (409, 404) | [bookings.created](docs/lab07/metrics-bookings-created.png), [duration](docs/lab07/metrics-bookings-operation-duration.png), [gauge](docs/lab07/metrics-bookings-current-gauge.png), [aggregator.responses](docs/lab07/metrics-aggregator-responses.png), [catalog gauge](docs/lab07/metrics-catalog-screenings-upcoming.png) |
| Resources | усі сервіси з `WithHttpHealthCheck`: зелений — Healthy, під час збою SQL Server — `Running (Unhealthy)` | [усе працює](docs/lab07/dashboard-resources.png), [SQL Server зупинено](docs/lab07/dashboard-resources-sql-down.png) |

Скільки коштують повтори: коли reviews-api недоступний, запит із політикою «1 повтор, спроба 1 с» відповідає за ~2,2 с (на Windows відмова в з'єднанні з `localhost` приходить через ~2 с: спершу `::1`, потім `127.0.0.1`, тому кожна спроба обривається таймаутом 1 с). Без власної політики (значення за замовчуванням: 3 повтори від 2 с, спроба 10 с) той самий запит чекав би до 30 с. Після розмикання ланцюга часткова відповідь приходить за 10–20 мс. Коли всі сервіси працюють, повтори не відбуваються і затримку не додають.

Відповіді на контрольні питання — [docs/lab07-control-questions.md](docs/lab07-control-questions.md).

## 9. Лаб. 08: подієва архітектура з RabbitMQ

Каталог (власник фільмів і розкладу) публікує інтеграційні події, Бронювання і Відгуки оновлюють свої копії за політикою дублювання з Лаб. 01 (розділ [10](#10-політика-дублювання-даних)). Відповідність термінам завдання: «Products у базі Замовлень» — копія сеансів `dbo.Screenings` у CinemaBooking (orders-api = `booking-api`), «productName у Відгуках» — `movieTitle` у колекціях `reviews` і `discussions`, `ProductPriceChanged` — `ScreeningPriceChangedEvent`, `ProductRenamed` — `MovieRenamedEvent`.

```
catalog-api ──PublishAsync після SaveChanges──► catalog-events (topic, durable)
                                                   │ screening.* , movie.*            │ movie.*
                                                   ▼                                  ▼
                                      booking.catalog-sync                 reviews.catalog-sync        (durable, x-dead-letter-exchange)
                                       │ BackgroundService                   │ BackgroundService
                                       ▼                                     ▼
                     dbo.ProcessedEvents + dbo.Screenings (1 транзакція)   processedEvents + updateMany reviews / discussions
               nack / ліміт повторів ─► catalog-events.dlx (direct) ─► booking.catalog-sync.dlq | reviews.catalog-sync.dlq
```

### 9.1. Де що лежить

| Що | Де |
|---|---|
| RabbitMQ в AppHost: `AddRabbitMQ("messaging").WithDataVolume(...).WithManagementPlugin(port: 15672)`, `WithReference(messaging).WaitFor(messaging)` для catalog-api, booking-api, reviews-api | [Platform.AppHost/AppHost.cs](Platform.AppHost/AppHost.cs) |
| Підключення `builder.AddRabbitMQClient("messaging")` (Aspire.RabbitMQ.Client 13.6.5 → RabbitMQ.Client 7.x: `IConnection` singleton, health check `RabbitMQ.Client` у `/health/ready` зі статусом Degraded) | `Program.cs` сервісів: [Catalog](Services/Catalog/CatalogService.Api/Program.cs), [Booking](Services/Booking/BookingService.Api/Program.cs), [Reviews](Services/Reviews/Reviews.WebApi/Program.cs); [MessagingHealthChecks.cs](Platform.EventBus/MessagingHealthChecks.cs) |
| Спільна інфраструктура RabbitMQ (підключення, топологія, publisher, consumer) | [Platform.EventBus](Platform.EventBus) |
| Базовий record події (`EventId`, `OccurredAt`, `CorrelationId`, `SchemaVersion`) | [Platform.EventBus/IntegrationEvent.cs](Platform.EventBus/IntegrationEvent.cs) |
| `IEventPublisher` → `RabbitMqEventPublisher`: JSON camelCase, `Persistent`, `ContentType`, `MessageId = EventId`, `Type`, заголовок `x-correlation-id`, publisher confirms, лог публікації | [IEventPublisher.cs](Platform.EventBus/IEventPublisher.cs), [RabbitMqEventPublisher.cs](Platform.EventBus/RabbitMqEventPublisher.cs), [MessagingJson.cs](Platform.EventBus/MessagingJson.cs) |
| Декларативна топологія: topic exchange, черга на сервіс, bindings, `x-dead-letter-exchange`, DLQ прив'язана до DLX | [Platform.EventBus/EventTopology.cs](Platform.EventBus/EventTopology.cs) |
| Базовий споживач: `HandleDeliveryAsync` (ack / retry з `x-retry-count` / nack у DLQ), моніторинг глибини DLQ | [Platform.EventBus/IntegrationEventConsumer.cs](Platform.EventBus/IntegrationEventConsumer.cs) |
| Передача контексту трасування: Inject / Extract W3C `traceparent`, Activity `Producer` / `Consumer` з тегами `messaging.*` | [Platform.EventBus/TracePropagation.cs](Platform.EventBus/TracePropagation.cs); `.AddSource("Platform.Messaging")`, `.AddMeter("Platform.Messaging")` — [Platform.ServiceDefaults/Extensions.cs](Platform.ServiceDefaults/Extensions.cs); CorrelationId у Baggage — [CorrelationId.cs](Platform.ServiceDefaults/CorrelationId.cs) |
| Події Каталогу (exchange, routing keys, record-и в минулому часі) і publisher `CatalogIntegrationEventService` | [CatalogService.Api/IntegrationEvents](Services/Catalog/CatalogService.Api/IntegrationEvents) |
| Публікація після `SaveChangesAsync` (через `ICatalogIntegrationEventService`) | [ScreeningService.cs](Services/Catalog/CatalogService.Bll/Services/ScreeningService.cs) (`CreateAsync`, `ChangePriceAsync`, `CancelAsync`), [MovieService.cs](Services/Catalog/CatalogService.Bll/Services/MovieService.cs) (`UpdateAsync` → `MovieRenamedEvent`) |
| Споживач Бронювання (`BackgroundService`: канал, топологія, `BasicQos(10)`, `AsyncEventingBasicConsumer`, `BasicConsumeAsync(autoAck: false)`, `stoppingToken`) | [BookingService.Api/IntegrationEvents/CatalogEventsConsumer.cs](Services/Booking/BookingService.Api/IntegrationEvents/CatalogEventsConsumer.cs) |
| Обробники Бронювання — по одному на тип події, `ProcessedEvents` у тій самій транзакції | [BookingService.Api/IntegrationEvents](Services/Booking/BookingService.Api/IntegrationEvents) ([CatalogSyncHandlerBase.cs](Services/Booking/BookingService.Api/IntegrationEvents/Handlers/CatalogSyncHandlerBase.cs)) |
| Таблиця `dbo.ProcessedEvents` (PRIMARY KEY `EventId`), `PriceSyncedAt` / `TitleSyncedAt` | [db/p1/schema.sql](db/p1/schema.sql), [ProcessedEventRepository.cs](Services/Booking/BookingService.Dal/DapperRepositories/ProcessedEventRepository.cs), [ScreeningRepository.cs](Services/Booking/BookingService.Dal/DapperRepositories/ScreeningRepository.cs) |
| Споживач і обробник Відгуків | [Reviews.WebApi/IntegrationEvents/CatalogEventsConsumer.cs](Services/Reviews/Reviews.WebApi/IntegrationEvents/CatalogEventsConsumer.cs), [Reviews.WebApi/IntegrationEvents](Services/Reviews/Reviews.WebApi/IntegrationEvents) → команда [SyncMovieTitle.cs](Services/Reviews/Reviews.Application/Movies/Commands/SyncMovieTitle.cs) |
| `processedEvents` / `movieTitleSync` у MongoDB, `updateMany` в `reviews` і `discussions` | [IntegrationEventStore.cs](Services/Reviews/Reviews.Infrastructure/Persistence/IntegrationEventStore.cs), [ReviewRepository.cs](Services/Reviews/Reviews.Infrastructure/Persistence/Repositories/ReviewRepository.cs) |

### 9.2. Події

| Подія (`BasicProperties.Type`) | Routing key | Коли | Хто отримує | Що змінюється |
|---|---|---|---|---|
| `ScreeningScheduledEvent` | `screening.scheduled` | `POST /api/screenings` | Бронювання | новий рядок у копії `dbo.Screenings` (з розміром зали) |
| `ScreeningPriceChangedEvent` | `screening.price_changed` | `PUT /api/screenings/{id}/price` (якщо ціна справді змінилася) | Бронювання | `BasePrice` копії; `Tickets.UnitPrice` оформлених бронювань — **ні** (знімок) |
| `ScreeningCancelledEvent` | `screening.cancelled` | `POST /api/screenings/{id}/cancel` | Бронювання | `IsActive = 0` — нові бронювання на сеанс відхиляються |
| `MovieRenamedEvent` | `movie.renamed` | `PUT /api/movies/{id}` (якщо назва змінилася) | Бронювання, Відгуки | `MovieTitle` в усіх сеансах фільму; `movieTitle` в усіх відгуках і обговореннях |

Події незмінні (`sealed record` з позиційними параметрами), самодостатні й мають назви в минулому часі. Кожен сервіс тримає свою копію контракту (як в eShop), спільної бібліотеки контрактів немає. Збігатися мають назва типу і JSON-поля. Сумісність: нові поля лише додаються (невідомі поля споживач ігнорує), а несумісна версія (`x-schema-version` > підтримуваної) одразу йде в DLQ.

### 9.3. Надійність

* **Після збереження.** Бізнес-операції Каталогу викликають `integrationEvents.Publish…Async` (→ `IEventPublisher.PublishAsync`) лише після успішного `SaveChangesAsync`; при винятку (409, правило домену) подія не йде (тест `Failed_save_publishes_nothing`). Publisher чекає підтвердження брокера (publisher confirms); повідомлення persistent, exchange і черги durable. Якщо брокер недоступний уже після COMMIT, помилка логується з `EventId` / типом / `CorrelationId`, а клієнт отримує 200. Таку подію втрачено. Гарантію «зміна ⇔ подія» дав би Transactional Outbox: він не реалізований, див. [контрольне питання 6](docs/lab08-control-questions.md#6-як-гарантувати-що-подія-буде-опублікована-лише-після-успішного-збереження-в-бд-і-не-загубиться-що-таке-transactional-outbox).
* **Ручне підтвердження.** `BasicAck` — лише після того, як обробник зберіг зміни. Не підтверджене повідомлення (сервіс упав, зупинився) брокер віддасть знову.
* **Ідемпотентність.** Бронювання: `INSERT dbo.ProcessedEvents(EventId)` і зміна копії — одна транзакція; повтор → помилка 2627 → `Duplicate … пропущено` → ack. Відгуки (MongoDB standalone, без транзакцій): `updateMany` з фільтром «назва ≠ нова» (повтор нічого не змінює), потім `processedEvents` з `_id = EventId`.
* **Порядок подій.** Повтор повертається в кінець черги, тож подія може прийти після новішої. `PriceSyncedAt` / `TitleSyncedAt` (Бронювання) і `movieTitleSync` (Відгуки) зберігають `OccurredAt` останньої застосованої зміни, і старіша подія її не перезапише.
* **Retry / DLQ.**

  | Випадок | Рішення | Лог |
  |---|---|---|
  | успіх | `BasicAck` | `Acked … оброблено за N мс` |
  | дубль `EventId` | нічого не змінено, `BasicAck` | `Duplicate … пропущено` |
  | некоректний JSON, невідомий тип, несумісна версія, невалідні дані | `BasicNack(requeue: false)` → DLQ одразу | `Nack … → DLQ …: постійна помилка` (Error) |
  | тимчасова помилка (БД, мережа) | копія з `x-retry-count + 1` у ту саму чергу через 1 / 2 / 4 с, оригінал — `BasicAck` | `Retry 1/3 …` (Warning зі stack trace) |
  | вичерпано 3 повтори | `BasicNack(requeue: false)` → DLQ | `Nack … вичерпано 3 повтори` (Error) |

  Глибина DLQ — gauge `messaging.dlq.depth`; лічильник `messaging.events.consumed{outcome}` і гістограма `messaging.process.duration` — Meter `Platform.Messaging` (у проєкті Platform.EventBus; назви ActivitySource і Meter — як у методичці).
* **Логи.** Кожне рішення логується структуровано (`EventId`, `EventType`, `CorrelationId`, `Queue`, `RetryCount` — і як властивості scope); обробники додають ідентифікатори сутностей (`ScreeningId`, `MovieId`). У Dashboard логи публікації й обробки в трьох сервісах знаходяться фільтром `CorrelationId`.

### 9.4. Перевірки «Перед здачею» і скріни

Сценарій — [docs/lab08/scripts/demo.js](docs/lab08/scripts/demo.js), вивід — [docs/lab08/demo-report.txt](docs/lab08/demo-report.txt) (короткий звіт) і [docs/lab08/demo-output.txt](docs/lab08/demo-output.txt) (з логами з Dashboard).

Платформа запускалась через AppHost (RabbitMQ 4.3, том `cinema-platform-rabbitmq-data`). Перед сценарієм `/health/ready` усіх трьох сервісів — `Healthy`, зокрема перевірка Aspire `RabbitMQ.Client`.

| Перевірка | Результат | Скріни / дані |
|---|---|---|
| Management UI: exchanges, черги, bindings, DLX | `catalog-events` (topic, durable): `booking.catalog-sync` ← `screening.*`, `movie.*`; `reviews.catalog-sync` ← `movie.*`; `catalog-events.dlx` (direct) → `<черга>.dlq`; у черг ознаки `D`, `DLX`, `DLK` | [exchanges](docs/lab08/rabbitmq-exchanges.png), [bindings catalog-events](docs/lab08/rabbitmq-catalog-events-bindings.png), [bindings DLX](docs/lab08/rabbitmq-dlx-bindings.png), [черги](docs/lab08/rabbitmq-queues.png), [черга Бронювання](docs/lab08/rabbitmq-booking-queue-features.png), [bindings.json](docs/lab08/bindings.json) |
| Зміна ціни в Каталозі | `PUT /api/screenings/1/price` → копія сеансу 1 у Бронюванні 300 → **305** за ~10 мс після публікації; квитки оформленого бронювання №1 лишилися по **250** (знімок) | [trace HTTP → Publish → Consume → DB](docs/lab08/trace-price-changed-e2e.png), [логи](docs/lab08/logs-e2e-price.png), [e2e-result.json](docs/lab08/e2e-result.json) |
| Перейменування фільму | `PUT /api/movies/1` → нова назва в сеансах копії Бронювання, у **всіх** відгуках і обговореннях фільму; один trace на 3 сервіси (gateway → catalog-api → booking-api + reviews-api → SQL Server / MongoDB) | [trace](docs/lab08/trace-movie-renamed-e2e.png) |
| Та сама подія двічі (той самий `EventId`) | 1-ша доставка: ціна 315 → 325; 2-га (у тілі 999): `Duplicate … пропущено`, ціна лишилась 325 | [логи](docs/lab08/logs-duplicate.png) |
| Некоректний JSON через Management API / UI | `Nack … → DLQ booking.catalog-sync.dlq: постійна помилка` без повторів; у DLQ заголовок `x-death` (`reason: rejected`) | [логи](docs/lab08/logs-dlq-malformed.png), [повідомлення в DLQ](docs/lab08/rabbitmq-dlq-message.png), [dlq-booking-messages.json](docs/lab08/dlq-booking-messages.json) |
| Несумісна версія (`x-schema-version: 2`) | обидва споживачі одразу відправили в свої DLQ | [логи](docs/lab08/logs-dlq-schema-version.png) |
| SQL Server призупинено (`docker pause`) на час обробки | перша спроба впала за таймаутом підключення → `Retry 1/3 … через 1000 мс` (копія з `x-retry-count: 1`) → після відновлення оброблено, ціна застосована | [логи](docs/lab08/logs-retry.png) |
| booking-api зупинено (кнопка Dashboard), змінено 3 ціни | Каталог відповідає 200; у `booking.catalog-sync` чекають **3** повідомлення, `consumers: 0`; після запуску всі три ціни застосовано | [черги](docs/lab08/rabbitmq-queues-booking-offline.png), [повідомлення в черзі](docs/lab08/booking-offline-waiting-messages.json), [логи](docs/lab08/logs-booking-offline.png) |
| Метрики | `messaging.events.consumed` з тегом `outcome` = processed / retry / dead_letter, `messaging.dlq.depth`, `messaging.process.duration` | [метрика](docs/lab08/metrics-messaging-consumed.png), [ресурси](docs/lab08/dashboard-resources.png) |
| Тести | 151 з 151 з базами (Booking 42, Catalog 49, Reviews 60). Нові: ack / nack / retry / DLQ споживача (`IntegrationEventConsumerTests`), ідемпотентність і транзакція обробників (`CatalogSyncHandlersTests`), публікація лише після `SaveChanges` (`MovieServiceTests`), `SyncMovieTitle` і MongoDB `processedEvents` / `movieTitleSync` (`MovieRenamedSyncTests`, `IntegrationEventStoreTests`) | |

Відповіді на контрольні питання — [docs/lab08-control-questions.md](docs/lab08-control-questions.md).

## 10. Лаб. 09: автентифікація та авторизація

Платформа приймає токени трьох Identity Provider-ів. Схема за замовчуванням `Platform` ([PlatformAuth.cs](Platform.ServiceDefaults/Security/PlatformAuth.cs)) — policy scheme: за claim `iss` токена вона передає перевірку потрібній JwtBearer-схемі:

| `iss` токена | Схема | Перевірка |
|---|---|---|
| `cinema-auth-service` | `AuthService` | HS256, спільний секрет `Jwt:SecretKey` (параметр-секрет AppHost `jwt-secret`) |
| `…/realms/DevRealmDrivers` | `Keycloak` | `AddKeycloakJwtBearer` (Aspire), ключі з JWKS realm |
| інше | `IdentityServer` | `Authority = http://localhost:5010`, `Audience = <api>_api` |

Усі схеми — `MapInboundClaims = false`, `RoleClaimType = "role"`: claims лишаються такими, як у токені (`sub`, `role`, `scope`, `authorization`).

### 10.1. Частина 1: Auth Service (ASP.NET Identity + JWT)

[Services/Auth/Auth.Api](Services/Auth/Auth.Api) — база `IdentityDb` у тому самому SQL Server (Aspire: `sql.AddDatabase("IdentityDb")`), міграція [Migrations/…_InitialIdentity](Services/Auth/Auth.Api/Migrations).

* `ApplicationUser : IdentityUser` (+ `FullName`, `CreatedAt`, `LastLoginAt`, `RefreshTokens`); `AddIdentity` з правилами: пароль ≥ 8 символів, цифра, велика й мала літери; lockout 5 спроб / 15 хв; `RequireConfirmedEmail`; унікальний email.
* **Access token** — 15 хв, HS256, claims `sub` (userId), `unique_name` (username), `email`, `role`, `jti` ([JwtTokenService.cs](Services/Auth/Auth.Api/Services/JwtTokenService.cs)).
* **Refresh token** — 64 випадкові байти, 7 днів; у БД лише SHA-256 хеш (таблиця `RefreshTokens`: створено / ким, відкликано / ким / причина, `ReplacedByTokenHash`). Клієнт отримує його лише в cookie `refresh_token` (`HttpOnly`, `SameSite=Strict`, `Path=/auth`).
* **Rotation**: кожен `refresh-token` відкликає старий токен і видає нову пару. Повторне використання вже відкликаного токена (reuse detection) відкликає всі активні токени користувача.
* Email verification і password reset — одноразові токени Identity (Data Protection, 24 год), лист пише `MockEmailSender` (у Development листи видно на `GET /auth/dev/emails`). Вхід до підтвердження email — 403. `reset-password` і `change-password` відкликають усі refresh tokens.
* Ролі `User` і `Admin` створюються на старті ([IdentitySeeder.cs](Services/Auth/Auth.Api/Data/IdentitySeeder.cs)), разом з адміністратором `admin` (пароль — параметр-секрет AppHost `auth-admin-password`).

| Endpoint | Доступ |
|---|---|
| `POST /auth/register`, `/auth/login`, `/auth/refresh-token`, `/auth/verify-email`, `/auth/resend-verification`, `/auth/forgot-password`, `/auth/reset-password` | анонімно |
| `POST /auth/revoke-token`, `/auth/logout`, `/auth/change-password` | JWT |
| `GET /users/{id}`, `PUT /users/{id}`, `GET /users/{id}/refresh-tokens` | власник або Admin |
| `GET /users`, `DELETE /users/{id}`, `GET/POST /users/{id}/roles`, `DELETE /users/{id}/roles/{role}` | `[Authorize(Roles = "Admin")]` |

Мікросервіси використовують claims у бізнес-логіці: `GET /api/bookings` для ролі User повертає лише власні бронювання (за email з токена), `GET /api/bookings/{id}` чужого бронювання — 404; автор відгуку береться з токена.

### 10.2. Частина 2: Duende IdentityServer

[Platform.IdentityServer](Platform.IdentityServer) — окремий контейнер SQL Server `identityserver-sql` з базою `IdentityServerDb`; `AddIdentityServer().AddAspNetIdentity<ApplicationUser>().AddConfigurationStore().AddOperationalStore()`; міграції трьох контекстів у `Data/Migrations`; Quickstart UI (`Pages/`). Порт **5010** (5000 зайнятий Gateway). Тестові користувачі: `alice` (admin), `bob` (user), пароль `Pass123$`.

| Client | Flow | Scopes |
|---|---|---|
| `postman` | Authorization Code (confidential, secret) + refresh tokens | `openid profile email roles orders_api orders.read orders.write products_api products.read products.write reviews_api` |
| `aggregator_service` | Client Credentials (secret — параметр-секрет AppHost `aggregator-client-secret`) | `orders_api products_api reviews_api` |
| `swagger` | Authorization Code + **PKCE**, public client без secret | `openid profile orders_api` |

API Resources `orders_api`, `products_api`, `reviews_api`, `payments_api` (user claims `name`, `email`, `role`). Сервіси перевіряють `Audience` і мають scope-політики (`orders.read`, `orders.write`, `products.read` …): scope `orders_api` дає читання, `orders.write` — запис. Aggregator отримує токен Client Credentials через `Duende.AccessTokenManagement` (кешується до закінчення строку) і додає його до всіх HTTP- і gRPC-викликів сервісів.

### 10.3. Частина 3: Keycloak + Pulumi

Keycloak піднімає Aspire (траєкторія А): `builder.AddKeycloak("keycloak", 8080).WithDataVolume(...)`; сервіси — `AddKeycloakJwtBearer(serviceName: "keycloak", realm: "DevRealmDrivers")`. Realm створює Pulumi-проєкт [infra/keycloak](infra/keycloak):

* [PermissionMatrix.cs](infra/keycloak/PermissionMatrix.cs) — матриця з методички: Resource Server-и `orders-api`, `products-api`, `payments-api`, їхні scopes і ролі, яким кожен scope дозволено;
* [KeycloakStack.cs](infra/keycloak/KeycloakStack.cs) — realm, realm-ролі `admin / manager / user / guest` і групи ролей (`admins`, `managers`, `users`, `guests`) з атрибутом `permissions`, обчисленим з тієї ж матриці; на кожному Resource Server: authorization scopes, resource, role policy на кожну роль, scope permission на кожен scope (Decision Strategy AFFIRMATIVE, Policy Enforcement ENFORCING); composite-роль `platform-reader` для service account; client scopes `*_mgmt` з audience mappers; тестові користувачі (тимчасові паролі); outputs `RealmUrl`, `AdminConsoleUrl`, `ClientIds`, `ClientSecrets`;
* [ClientFactory.cs](infra/keycloak/ClientFactory.cs) (factory pattern: Authorization Code, PKCE, Client Credentials, Resource Server) і [KeycloakExtensions.cs](infra/keycloak/KeycloakExtensions.cs) (extension methods: default scopes, mapper ролей, **protocol mapper для claim `permissions`**, audience scope).

```powershell
cd infra/keycloak
pulumi login --local                     # або PULUMI_BACKEND_URL
pulumi stack init dev
pulumi config set --secret adminPassword (dotnet user-secrets list --project ..\..\Platform.AppHost | sls 'keycloak-password').ToString().Split(' = ')[1]
pulumi config set --secret userPassword "<пароль тестових користувачів>"
pulumi preview                           # 99 ресурсів: realm, ролі, групи, clients, mappers, scopes, policies, permissions, users
pulumi up
pulumi stack output                      # RealmUrl, AdminConsoleUrl, ClientIds, ClientSecrets ([secret])
pulumi destroy                           # після демонстрації
```

Сервіс приймає рішення локально, лише з токена: `[RequirePermission("orders:update")]` — це `AuthorizeAttribute` з політикою, яку перевіряє `PermissionAuthorizationHandler` ([PermissionAuthorization.cs](Platform.ServiceDefaults/Security/PermissionAuthorization.cs)). Джерело permissions залежить від IdP: Keycloak — claim `permissions` звичайного access token (protocol mapper: токен manager містить `realm_access.roles = [manager]` і `permissions` = orders:read / update / approve, products:read / update / publish — [jwt-keycloak-manager.json](docs/lab09/jwt-keycloak-manager.json)) або `authorization.permissions[].scopes` у RPT (`grant_type=urn:ietf:params:oauth:grant-type:uma-ticket`, `audience=<resource server>`); IdentityServer — scopes; Auth Service — ролі (Admin — усе, User — `orders:read`, `orders:create`, `products:read`). `[RequirePermission]` стоїть на всіх endpoints booking-api (orders), catalog-api (products) і payments-api; payments-api додатково має scope-політику `payments_api`. Нестача permission — 403 (а не 500). Guest має `products:read` «лише публічні товари»: список фільмів для того, хто не має `products:update` / `products:publish`, містить лише опубліковані, а картка неопублікованого фільму — 404.

**Фактична матриця** (через Gateway, токени Keycloak, [docs/lab09/matrix.md](docs/lab09/matrix.md)):

| endpoint | без токена | admin | manager | user | guest |
|---|---|---|---|---|---|
| `GET /api/bookings` | 401 | 200 | 200 | 200 | 403 |
| `POST /api/bookings` | 401 | 201 | 403 | 201 | 403 |
| `PUT /api/bookings/{id}` | 401 | 200 | 200 | 403 | 403 |
| `POST /api/bookings/{id}/approve` | 401 | 204 | 204 | 403 | 403 |
| `DELETE /api/bookings/{id}` | 401 | 204 | 403 | 403 | 403 |
| `GET /api/movies` | 401 | 200 | 200 | 200 | 200 |
| `POST /api/movies` | 401 | 201 | 403 | 403 | 403 |
| `PUT /api/movies/{id}` | 401 | 200 | 200 | 403 | 403 |
| `POST /api/movies/{id}/publish` | 401 | 200 | 200 | 403 | 403 |
| `DELETE /api/movies/{id}` | 401 | 204 | 403 | 403 | 403 |
| `GET /api/payments` | 401 | 200 | 403 | 403 | 403 |
| `POST /api/payments/process` | 401 | 201 | 403 | 403 | 403 |
| `POST /api/payments/refund` | 401 | 200 | 403 | 403 | 403 |

`orders` = booking-api (`/api/bookings`, `approve` — синонім `confirm`), `products` = catalog-api (`/api/movies`, публікація — нове поле `IsPublished`, міграція `AddMoviePublishing`), `payments` = payments-api. Для DELETE бронювання використовується заздалегідь скасоване бронювання (інакше бізнес-правило дає 409). Guest для orders-api і всі, крім admin, для payments-api не отримують жодного permission: Keycloak відмовляє в RPT, тож запит іде зі звичайним токеном без `authorization` — 403.

Після `pulumi up` користувачі мають тимчасові паролі (required action `UPDATE_PASSWORD`, [first-login-after-pulumi-up.md](docs/lab09/first-login-after-pulumi-up.md)). Після `pulumi destroy` + `up` у realm нові ключі підпису: сервіси перечитують JWKS автоматично (`RefreshOnIssuerKeyNotFound`, не частіше ніж раз на 5 хв).

### 10.4. Демонстрація

Скрипти [docs/lab09/scripts](docs/lab09/scripts) проходять усі flows і записують результат: [demo-auth.md](docs/lab09/demo-auth.md) (Частина 1), [demo-is.md](docs/lab09/demo-is.md) (Частина 2), [demo-kc.md](docs/lab09/demo-kc.md) (Частина 3). Логи `pulumi preview / up / stack output / destroy` і оновлення стеку (групи + mapper `permissions`, `pulumi-up-update.txt`) — у [docs/lab09/pulumi](docs/lab09/pulumi). Колекція Postman — [docs/lab09/Lab09.postman_collection.json](docs/lab09/Lab09.postman_collection.json) (секрети задаються змінними колекції).

Декодовані JWT: [Auth Service з ролями](docs/lab09/jwt-auth-service.json), [Client Credentials без `sub`](docs/lab09/jwt-client-credentials.json), [Keycloak manager з permissions](docs/lab09/jwt-keycloak-manager.json), [IdentityServer, користувач з роллю](docs/lab09/jwt-identityserver-user.json).

Тести: `Services/Auth/Auth.Tests` (31) — JWT (claims, 15 хв, 7 днів, хеш), матриця permissions manager (RPT і claim `permissions`), ролі Auth Service, scope-політики IdentityServer. API-тести сервісів відправляють токен адміністратора Auth Service, тож проходять через справжній конвеєр автентифікації.

## 11. Лаб. 10: розгортання в Kubernetes (Aspir8 і ручні маніфести)

Кластер — Kubernetes у Docker Desktop (режим kubeadm, контекст `docker-desktop`). Локальні образи Docker Desktop видно кластеру без реєстру, тому скрізь `imagePullPolicy: IfNotPresent`.

### 11.1. Частина 1: уся платформа через Aspir8 (aspirate)

```powershell
dotnet tool install -g aspirate               # 9.1.0
cd Platform.AppHost
aspirate init                                  # реєстр не задається, тег образів lab10 -> aspirate.json
aspirate generate --image-pull-policy IfNotPresent --include-dashboard false
powershell -ExecutionPolicy Bypass -File .\aspirate-protect-secrets.ps1
aspirate apply -k docker-desktop
kubectl get pods,services
kubectl port-forward service/gateway 8080:8080   # http://localhost:8080/api/products
aspirate destroy -k docker-desktop               # перед Частиною 2
```

`aspirate generate` будує Aspire-маніфест (`dotnet run --publisher manifest`) і образи 8 проєктів (`dotnet publish /t:PublishContainer`, `<ресурс>:lab10`). Потім він створює kustomize-маніфести в [Platform.AppHost/aspirate-output](Platform.AppHost/aspirate-output): 8 Deployment, 6 StatefulSet (SQL Server ×2, MongoDB, Redis, RabbitMQ, Keycloak), 14 ClusterIP Service, ConfigMap і Secret для кожного ресурсу. Зведений вигляд усіх об'єктів без Secret — [all-resources.rendered.yaml](Platform.AppHost/aspirate-output/all-resources.rendered.yaml).

Щоб модель AppHost коректно публікувалась у Kubernetes, додано [KubernetesPublishExtensions.cs](Platform.AppHost/KubernetesPublishExtensions.cs). Ці налаштування діють **лише в режимі публікації**, тож локальний `dotnet run` не змінився:

| Проблема | Рішення |
|---|---|
| Aspire 13 передає сервісам властивості підключення (`CATALOGDB_PASSWORD`, `REDIS_URI` …), а aspirate кладе їх у відкритий ConfigMap | `ForKubernetes()`: `WithReferenceEnvironment(ConnectionString \| ServiceDiscovery)` і вилучення `*_HOST/_PORT/_PASSWORD/_URI…` |
| endpoint `https` за замовчуванням і фіксований порт Gateway 5000 дублювали порти Service | `ForKubernetes()` прибирає endpoints `https` і `public` |
| aspirate 9.1 не підтримує `annotated.string` (URI-кодовані паролі MongoDB / RabbitMQ) — у рядку підключення лишався б плейсхолдер | `WithMongoConnectionForKubernetes`, `WithRabbitMqConnectionForKubernetes` |
| Keycloak у режимі публікації запускається як `start` (вимагає TLS і hostname) | `WithDevModeInKubernetes()` → `start-dev` |
| `IdentityServer__Authority` = `http://localhost:5010` | `WithIdentityServerAuthority` → `http://identityserver:8080` у кластері |
| у Production сідінг каталогу вимкнено, а `/api/products` має повертати товари | `ASPNETCORE_ENVIRONMENT=Staging` для навчального кластера |
| імена endpoints Kestrel `Http` / `Grpc` — великі літери недопустимі в іменах портів Kubernetes | у `appsettings.json` сервісів перейменовано на `http` / `grpc` |

Також змінено код сервісів:
* у Kubernetes поди стартують паралельно, тож міграції й сідінг на старті повторюються, поки база не готова (`RunWithRetryAsync`, [StartupRetry.cs](Platform.ServiceDefaults/StartupRetry.cs)), а не валять процес;
* Booking створює базу, якщо її ще немає (локально базу створював Aspire).

**Секрети.** aspirate захищає лише `ConnectionStrings__*` і `MSSQL_SA_PASSWORD`: шифрує їх паролем у `aspirate-state.json` і створює з них Secret під час `apply`. Решту параметрів-секретів [aspirate-protect-secrets.ps1](Platform.AppHost/aspirate-protect-secrets.ps1) переносить з `configMapGenerator` у `secretGenerator` з файлом `.<ресурс>.extra.secrets`. `aspirate-state.json` і файли `.*.secrets` є в `.gitignore`, тож у `aspirate-output` немає жодного значення секрету.

Результат ([docs/lab10/aspirate-apply.md](docs/lab10/aspirate-apply.md), [знімок](docs/lab10/screenshots/01-aspirate-apply-pods-services.jpg)):
* 14 подів Running, 0 перезапусків;
* через `port-forward` Gateway працює вся платформа: `/api/products` (7 фільмів), `/api/bookings`, `/api/reviews`, `/api/aggregator/movies/1/full` (gRPC + Client Credentials токен IdentityServer у кластері), `/api/payments`, вхід admin в Auth Service;
* у логах — лише попередження про повтор під час старту (база ще піднімалась) і короткочасні помилки підключення до Redis у перші секунди.

### 11.2. Частина 2: ручні Dockerfile і маніфести

* Багатоетапні Dockerfile — [Services/Catalog/CatalogService.Api/Dockerfile](Services/Catalog/CatalogService.Api/Dockerfile) (`Catalog.Api` у дереві структури) і [Platform.ApiGateway/Dockerfile](Platform.ApiGateway/Dockerfile). Етапи `build` (SDK: спершу лише `*.csproj` → `dotnet restore` окремим шаром, потім код і `dotnet build`), `publish` і `final` (образ `aspnet`, порт 8080).
* [deploy/k8s](deploy/k8s): `catalog-api-deployment.yaml` і `gateway-deployment.yaml` — 2 репліки, `imagePullPolicy: IfNotPresent`, `containerPort: 8080`, проби з Лаб. 07 (`startupProbe` `/health/startup`, `livenessProbe` `/health/live`, `readinessProbe` `/health/ready`), `resources`. `*-service.yaml` — ClusterIP, `selector` за лейблом `app`, `port: 80 → targetPort: 8080`. `catalog-sql.yaml` — SQL Server з PVC.
* Health endpoints зареєстровані в усіх середовищах, а не лише в Development (`MapDefaultEndpoints` у [Extensions.cs](Platform.ServiceDefaults/Extensions.cs)). Liveness перевіряє лише процес, readiness — SQL Server, міграції й Redis.

Контрольні точки ([docs/lab10/manual-deploy.md](docs/lab10/manual-deploy.md), [знімок](docs/lab10/screenshots/04-pod-recovery-and-readiness.jpg)):
* `kubectl delete pod` — Deployment одразу створює новий под;
* `kubectl scale deploy/catalog-sql --replicas=0` — поди catalog-api лишаються `Running`, але `0/1 READY`, endpoints Service порожні, RESTARTS = 0; після повернення бази поди знову Ready без перезапуску.

### 11.3. Частина 3: ConfigMap і Secret

* [configmap.yaml](deploy/k8s/configmap.yaml): `gateway-config` (`ASPNETCORE_ENVIRONMENT`, `services__catalog-api__http__0: http://catalog-api` — той самий формат, у якому адреси передавав Aspire, тому код Gateway не змінено) і `catalog-config` (Kestrel на 8080 / 8081, міграції й сідінг).
* Secrets створюються лише командою `kubectl create secret generic` (значення — зі змінних оточення, у YAML і git їх немає; повний сценарій — [deploy/k8s/README.md](deploy/k8s/README.md)):

  ```powershell
  kubectl create secret generic catalog-sql-secrets --from-literal=MSSQL_SA_PASSWORD="$env:SA_PASSWORD"
  kubectl create secret generic catalog-secrets --from-literal=ConnectionStrings__CatalogDb="$env:CATALOG_DB" --from-literal=Jwt__SecretKey="$env:JWT_KEY"
  kubectl create secret generic gateway-secrets --from-literal=Jwt__SecretKey="$env:JWT_KEY"
  ```

  Секрети: `catalog-secrets` (`ConnectionStrings__CatalogDb`, `Jwt__SecretKey`), `gateway-secrets` (`Jwt__SecretKey` — ключ підпису JWT з Лаб. 09), `catalog-sql-secrets`. Підключення — `envFrom: configMapRef / secretRef`.
* Перевірка: `curl http://localhost:8080/api/products` → 401 без токена, 200 з JWT ([знімок](docs/lab10/screenshots/02-manual-pods-services-and-api-products.jpg)). У логах Gateway: `route products / cluster catalog (http://catalog-api/)` ([знімок](docs/lab10/screenshots/03-api-products-gateway-log.jpg)).
* Зміна ConfigMap видна контейнеру лише після `kubectl rollout restart deploy/gateway`.
* `kubectl get secret gateway-secrets -o yaml` показує значення в Base64, яке декодується в ключ.

Порівняння власних маніфестів зі згенерованими — [docs/lab10/manifests-comparison.md](docs/lab10/manifests-comparison.md). Контрольні питання — [docs/lab10-control-questions.md](docs/lab10-control-questions.md).

## 12. Політика дублювання даних

Кожне поле має одного власника; інші сервіси зберігають знімок або копію (з Лаб. 01).

| Поле | Де зберігається | Власник | Політика |
|---|---|---|---|
| `Tickets.MovieTitle`, `HallName`, `StartsAt`, `UnitPrice` | CinemaBooking | Каталог | знімок на момент бронювання, не оновлюється |
| `Screenings.*` (MovieId, MovieTitle, HallName, StartsAt, BasePrice, IsActive …) | CinemaBooking | Каталог | копія; **оновлюється подіями** `ScreeningScheduled`, `ScreeningPriceChanged`, `ScreeningCancelled`, `MovieRenamed` (Лаб. 08) |
| `reviews.movieTitle`, `discussions.movieTitle` | cinema_reviews | Каталог | копія, **оновлюється подією** `MovieRenamed` (Лаб. 08) |
| `author.displayName` | cinema_reviews | Бронювання (Customers.FullName) | копія, оновлюється подією `CustomerRenamed` |
| `reviews.verifiedViewer` | cinema_reviews | Бронювання | знімок факту перегляду |
| `Movies.AverageRating`, `RatingsCount` | CinemaCatalog | Відгуки | копія, оновлюється подією `MovieRatingChanged` |

Aggregator нічого не зберігає: він читає актуальні дані у власників і показує розбіжності (наприклад, сеанс скасовано в каталозі, а в копії booking — ні) як `warnings`.

## 13. Документи

* [docs/lab10-control-questions.md](docs/lab10-control-questions.md) — відповіді на контрольні питання Лаб. 10; [docs/lab10/](docs/lab10) — результати aspirate apply і ручного розгортання, знімки екрана, порівняння маніфестів;
* [docs/lab09-control-questions.md](docs/lab09-control-questions.md) — відповіді на контрольні питання Лаб. 09; [docs/lab09/](docs/lab09) — колекція Postman, матриця, декодовані JWT, логи Pulumi;
* [docs/lab08-control-questions.md](docs/lab08-control-questions.md) — відповіді на контрольні питання Лаб. 08;
* [docs/lab07-control-questions.md](docs/lab07-control-questions.md) — відповіді на контрольні питання Лаб. 07;
* [docs/lab06-control-questions.md](docs/lab06-control-questions.md) — відповіді на контрольні питання Лаб. 06;
* [docs/lab05-control-questions.md](docs/lab05-control-questions.md) — відповіді на контрольні питання Лаб. 05;
* [docs/lab01-README.md](docs/lab01-README.md), [docs/lab01-control-questions.md](docs/lab01-control-questions.md) — бази даних (Лаб. 01);
* README сервісів: [Booking](Services/Booking/README.md), [Catalog](Services/Catalog/README.md), [Reviews](Services/Reviews/README.md).
