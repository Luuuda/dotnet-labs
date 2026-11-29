# Лаб. 10 — порівняння маніфестів aspirate і власних (додатково)

Обидва набори описують catalog-api і gateway. Ліворуч — `Platform.AppHost/aspirate-output/<ресурс>/`, згенеровані з моделі `AppHost.cs`. Праворуч — `deploy/k8s/`, написані вручну.

| Аспект | aspirate (`aspirate-output`) | Власні (`deploy/k8s`) |
|---|---|---|
| Структура | kustomize: на кожен ресурс `deployment.yaml` / `statefulset.yaml`, `service.yaml`, `kustomization.yaml` з `configMapGenerator` / `secretGenerator`; кореневий `kustomization.yaml` збирає всі 14 ресурсів | окремі `*-deployment.yaml`, `*-service.yaml`, `configmap.yaml`, `catalog-sql.yaml`; застосовуються `kubectl apply -f` |
| Обсяг | уся платформа: 8 проєктів + SQL Server ×2, MongoDB, Redis, RabbitMQ, Keycloak | лише gateway, catalog-api і SQL Server для каталогу |
| Образи | `dotnet publish /t:PublishContainer` без Dockerfile, тег `lab10` | власні багатоетапні Dockerfile, теги `catalog-api:v1`, `gateway:v1` |
| `imagePullPolicy` | `IfNotPresent` (параметр `--image-pull-policy`) | `IfNotPresent` |
| Репліки | `replicas: 1`, `strategy: Recreate`, `minReadySeconds: 60` | `replicas: 2` (стратегія RollingUpdate за замовчуванням) |
| Health-проби | **немає** liveness / readiness / startup | startup `/health/startup`, liveness `/health/live`, readiness `/health/ready` (endpoints Лаб. 07) |
| Ресурси | без `requests` / `limits` | `requests` і `limits` для кожного контейнера |
| Порти | порти Kestrel з моделі: catalog-api 5280 (REST) і 5281 (gRPC), Service має ті самі номери | Service `80 → 8080` (і `8081` для gRPC); Kestrel у поді — `http://+:8080` з ConfigMap |
| Адреси сервісів | `services__catalog-api__http__0=http://catalog-api:5280` з `WithReference` | `services__catalog-api__http__0=http://catalog-api` (DNS-ім'я Service, порт 80) |
| Конфігурація | ConfigMap `<ресурс>-env` з усіх змінних моделі (+ `ASPNETCORE_URLS`) | ConfigMap `gateway-config` / `catalog-config` лише з потрібними ключами |
| Секрети | aspirate шифрує паролем у `aspirate-state.json` лише `ConnectionStrings__*`, `MSSQL_SA_PASSWORD`, `POSTGRES_PASSWORD` і створює Secret під час `aspirate apply`. Решту параметрів-секретів (ключ JWT, паролі MongoDB / RabbitMQ / Redis / Keycloak) він поклав би у відкритий ConfigMap — це виправляє `aspirate-protect-secrets.ps1` (переносить їх у `secretGenerator` з файлом поза git) | Secrets створюються лише командою `kubectl create secret generic` (`deploy/k8s/README.md`), у YAML значень немає |
| Бази даних | StatefulSet з `volumeClaimTemplates` (PVC 1 Gi) | Deployment + PersistentVolumeClaim 2 Gi, `strategy: Recreate` |
| Середовище | `ASPNETCORE_ENVIRONMENT=Staging` (з `ForKubernetes` у AppHost) | gateway — `Production`, catalog-api — `Staging` (дозволяє сідінг) |

## Висновок

* **aspirate** розгортає всю платформу однією командою і переносить зв'язки між ресурсами з `AppHost.cs`: рядки підключення, адреси service discovery, томи. Але отримані маніфести — «мінімально робочі»:
  * немає проб і лімітів;
  * одна репліка;
  * частина секретів потрапляє у ConfigMap;
  * не всі типи ресурсів Aspire 13 підтримуються (`annotated.string`). Для них у `KubernetesPublishExtensions.cs` рядки підключення MongoDB і RabbitMQ будуються з параметра-пароля.
* **Власні маніфести** дають повний контроль: 2 репліки, проби з Лаб. 07, ресурси, PVC, явні ConfigMap і Secret. Через це Kubernetes і перезапускає завислий контейнер, і прибирає з балансування под без доступу до бази. Ціна — їх треба писати й підтримувати для кожного сервісу.

Практичний підхід: aspirate — для швидкого старту й інфраструктури, а критичні сервіси доповнювати власними маніфестами (або kustomize-патчами поверх `aspirate-output`) з пробами, репліками й лімітами.
