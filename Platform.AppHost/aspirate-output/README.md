# aspirate-output — маніфести всієї платформи, згенеровані Aspir8 (aspirate) з AppHost.cs

Kustomize: кореневий `kustomization.yaml` збирає 14 ресурсів. На кожен ресурс — `deployment.yaml` (сервіси) або `statefulset.yaml` (SQL Server ×2, MongoDB, Redis, RabbitMQ, Keycloak), `service.yaml` (ClusterIP) і `kustomization.yaml` з `configMapGenerator` (`<ресурс>-env`) і `secretGenerator`.

| Ресурс | Тип | Образ |
|---|---|---|
| gateway, aggregator, identityserver, auth-api, booking-api, catalog-api, reviews-api, payments-api | Deployment + Service | `<ресурс>:lab10` (`dotnet publish /t:PublishContainer`), `imagePullPolicy: IfNotPresent` |
| sql, identityserver-sql, mongo, redis, messaging, keycloak | StatefulSet + Service + PVC | офіційні образи з AppHost |

Зведений вигляд усіх об'єктів (14 ConfigMap, 8 Deployment, 6 StatefulSet, 14 Service — те, що створює `kubectl kustomize`, без Secret) — [all-resources.rendered.yaml](all-resources.rendered.yaml).

## Секретів у цій теці немає

* `ConnectionStrings__*` і `MSSQL_SA_PASSWORD` aspirate шифрує паролем у `aspirate-state.json` і створює з них Secret під час `aspirate apply` (файли `.<ресурс>.secrets` — тимчасові).
* Решту параметрів-секретів (ключ JWT, паролі MongoDB / Redis / RabbitMQ / Keycloak, client secret) `../aspirate-protect-secrets.ps1` переносить із відкритого `configMapGenerator` у `secretGenerator` `<ресурс>-extra-secrets` з файлом `.<ресурс>.extra.secrets`.
* `aspirate-state.json` і всі файли `.*.secrets` перелічено в `.gitignore`.

## Відтворення

```powershell
cd Platform.AppHost
aspirate init                      # один раз: реєстр не задається (локальні образи Docker Desktop), тег lab10 -> aspirate.json
aspirate generate --image-pull-policy IfNotPresent --include-dashboard false
powershell -ExecutionPolicy Bypass -File .\aspirate-protect-secrets.ps1
aspirate apply -k docker-desktop   # або: kubectl apply -k ./aspirate-output (після генерації файлів секретів)
kubectl get pods,services
kubectl port-forward service/gateway 8080:8080
aspirate destroy -k docker-desktop
```
