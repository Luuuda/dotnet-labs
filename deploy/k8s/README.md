# Лаб. 10 — ручне розгортання в Kubernetes (Docker Desktop)

Власні маніфести для **gateway** і **catalog-api** (+ SQL Server для каталогу). Автоматично згенеровані маніфести всієї платформи (Aspir8) лежать у [Platform.AppHost/aspirate-output](../../Platform.AppHost/aspirate-output).

| Файл | Що описує |
|---|---|
| `catalog-api-deployment.yaml` | Deployment catalog-api: 2 репліки, `imagePullPolicy: IfNotPresent`, порт 8080, startup / liveness / readiness з Лаб. 07, `envFrom` ConfigMap + Secret |
| `catalog-api-service.yaml` | ClusterIP Service `catalog-api`: 80 → 8080 (і gRPC 8081) |
| `gateway-deployment.yaml` | Deployment gateway: 2 репліки, liveness / readiness, `envFrom` gateway-config + gateway-secrets |
| `gateway-service.yaml` | ClusterIP Service `gateway`: 80 → 8080 |
| `catalog-sql.yaml` | SQL Server 2022 для каталогу (PersistentVolumeClaim), DNS-ім'я `catalog-sql` |
| `configmap.yaml` | ConfigMap `gateway-config` (адреси сервісів `services__<ім'я>__http__0`) і `catalog-config` |

Секретів у YAML немає: вони створюються командами нижче, значення беруться зі змінних оточення.

## 1. Кластер і образи

```powershell
kubectl config use-context docker-desktop
kubectl get nodes

# з кореня репозиторію; багатоетапні Dockerfile: SDK лише компілює, у фінальний образ aspnet іде результат publish
docker build -t catalog-api:v1 -f Services/Catalog/CatalogService.Api/Dockerfile .
docker build -t gateway:v1 -f Platform.ApiGateway/Dockerfile .
```

Docker Desktop (kubeadm) бачить локальні образи без реєстру, тому в Deployment стоїть `imagePullPolicy: IfNotPresent`.

## 2. Secrets — лише командою kubectl (значення не потрапляють у репозиторій)

```powershell
# PowerShell: значення в змінних оточення, у YAML і в git їх немає
$env:SA_PASSWORD = "<надійний пароль sa>"
$env:JWT_KEY     = "<ключ підпису JWT з Лаб. 09: dotnet user-secrets list --project Platform.AppHost | sls jwt-secret>"
$env:CATALOG_DB  = "Server=catalog-sql,1433;Database=CinemaCatalogEf;User Id=sa;Password=$env:SA_PASSWORD;TrustServerCertificate=True;Connect Timeout=15"

kubectl create secret generic catalog-sql-secrets `
  --from-literal=MSSQL_SA_PASSWORD="$env:SA_PASSWORD"

kubectl create secret generic catalog-secrets `
  --from-literal=ConnectionStrings__CatalogDb="$env:CATALOG_DB" `
  --from-literal=Jwt__SecretKey="$env:JWT_KEY"

kubectl create secret generic gateway-secrets `
  --from-literal=Jwt__SecretKey="$env:JWT_KEY"
```

Bash-варіант той самий: `--from-literal=ConnectionStrings__CatalogDb="$CATALOG_DB"`.

Дані Secret лише закодовані в Base64, а не зашифровані: `kubectl get secret gateway-secrets -o yaml` показує значення, яке декодується командою `base64 -d`. У production — шифрування etcd і зовнішні сховища (HashiCorp Vault, Azure Key Vault).

## 3. Застосування маніфестів

```powershell
kubectl apply -f deploy/k8s/configmap.yaml
kubectl apply -f deploy/k8s/catalog-sql.yaml
kubectl apply -f deploy/k8s/catalog-api-deployment.yaml -f deploy/k8s/catalog-api-service.yaml
kubectl apply -f deploy/k8s/gateway-deployment.yaml -f deploy/k8s/gateway-service.yaml

kubectl get pods,services
kubectl describe pod -l app=catalog-api        # події, стан startup / liveness / readiness
```

## 4. Перевірка: Gateway → catalog-api через DNS Kubernetes

```powershell
kubectl port-forward service/gateway 8080:80
# в іншому терміналі (усі маршрути, крім /auth, вимагають JWT — Лаб. 09):
curl http://localhost:8080/api/products                                    # 401 без токена
curl -H "Authorization: Bearer <JWT>" http://localhost:8080/api/products   # 200, фільми з catalog-api
kubectl logs deploy/gateway | Select-String catalog                         # Proxying to http://catalog-api/...
```

`/api/products` — маршрут Gateway на `catalog-api` (`/api/movies`). Gateway звертається до `http://catalog-api` (ConfigMap `services__catalog-api__http__0`), вбудований DNS Kubernetes перетворює це ім'я на адресу Service, а Service — на один із подів за лейблом `app=catalog-api`. IP-адреси ніде не прописані.

## 5. Контрольні точки

```powershell
# Deployment підтримує 2 репліки: видалений под одразу замінюється новим
kubectl delete pod <ім'я-пода-catalog-api>
kubectl get pods -l app=catalog-api -w

# Readiness: база недоступна -> поди Running, але 0/1 READY, трафіку не отримують і НЕ перезапускаються (liveness ок)
kubectl scale deploy/catalog-sql --replicas=0
kubectl get pods -l app=catalog-api            # READY 0/1, RESTARTS не зростає
kubectl get endpoints catalog-api              # без адрес подів
kubectl scale deploy/catalog-sql --replicas=1  # поди повертаються в Ready

# ConfigMap: контейнер бачить нове значення лише після перезапуску подів
kubectl edit configmap gateway-config
kubectl rollout restart deploy/gateway

# Secret: значення в Base64
kubectl get secret gateway-secrets -o jsonpath="{.data.Jwt__SecretKey}"
```

## 6. Прибирання

```powershell
kubectl delete -f deploy/k8s/
kubectl delete secret catalog-secrets gateway-secrets catalog-sql-secrets
```
