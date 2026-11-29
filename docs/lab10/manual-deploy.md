# Лаб. 10 — Частини 2–3: ручне розгортання (deploy/k8s)

$ docker build -t catalog-api:v1 -f Services/Catalog/CatalogService.Api/Dockerfile .


$ docker build -t gateway:v1 -f Platform.ApiGateway/Dockerfile .

catalog-api:v1  379MB
gateway:v1  347MB


SA_PASSWORD = CatS…(17 симв.), JWT_KEY = 2Fr7…(64 симв.) (ключ Лаб. 09 з user secrets AppHost)
$ kubectl create secret generic catalog-sql-secrets --from-literal=MSSQL_SA_PASSWORD="$SA_PASSWORD"
$ kubectl create secret generic catalog-secrets --from-literal=ConnectionStrings__CatalogDb="$CATALOG_DB" --from-literal=Jwt__SecretKey="$JWT_KEY"
$ kubectl create secret generic gateway-secrets --from-literal=Jwt__SecretKey="$JWT_KEY"

$ kubectl get secrets
NAME                  TYPE     DATA   AGE
catalog-secrets       Opaque   2      0s
catalog-sql-secrets   Opaque   1      0s
gateway-secrets       Opaque   1      0s

$ kubectl apply -f deploy\k8s\configmap.yaml
configmap/gateway-config created
configmap/catalog-config created

$ kubectl apply -f deploy\k8s\catalog-sql.yaml
persistentvolumeclaim/catalog-sql-data created
deployment.apps/catalog-sql created
service/catalog-sql created

$ kubectl apply -f deploy\k8s\catalog-api-deployment.yaml -f deploy\k8s\catalog-api-service.yaml
deployment.apps/catalog-api created
service/catalog-api created

$ kubectl apply -f deploy\k8s\gateway-deployment.yaml -f deploy\k8s\gateway-service.yaml
deployment.apps/gateway created
service/gateway created

Очікування Ready: catalog-sql 1, catalog-api 2, gateway 2 …
catalog-sql ready: true
catalog-api ready: true
gateway ready: true

$ kubectl get pods,services -o wide
NAME                               READY   STATUS    RESTARTS   AGE   IP          NODE             NOMINATED NODE   READINESS GATES
pod/catalog-api-5c8558c8d5-2wkzl   1/1     Running   0          27s   10.1.0.49   docker-desktop   <none>           <none>
pod/catalog-api-5c8558c8d5-4fg7k   1/1     Running   0          27s   10.1.0.50   docker-desktop   <none>           <none>
pod/catalog-sql-7db75f7886-7h6b2   1/1     Running   0          27s   10.1.0.48   docker-desktop   <none>           <none>
pod/gateway-5444b75b9b-bkldh       1/1     Running   0          27s   10.1.0.52   docker-desktop   <none>           <none>
pod/gateway-5444b75b9b-qzbz7       1/1     Running   0          27s   10.1.0.51   docker-desktop   <none>           <none>

NAME                  TYPE        CLUSTER-IP       EXTERNAL-IP   PORT(S)           AGE    SELECTOR
service/catalog-api   ClusterIP   10.102.10.190    <none>        80/TCP,8081/TCP   27s    app=catalog-api
service/catalog-sql   ClusterIP   10.100.63.173    <none>        1433/TCP          27s    app=catalog-sql
service/gateway       ClusterIP   10.105.131.152   <none>        80/TCP            27s    app=gateway
service/kubernetes    ClusterIP   10.96.0.1        <none>        443/TCP           135m   <none>

$ kubectl get endpoints catalog-api gateway
NAME          ENDPOINTS                                                  AGE
catalog-api   10.1.0.49:8081,10.1.0.50:8081,10.1.0.49:8080 + 1 more...   27s
gateway       10.1.0.51:8080,10.1.0.52:8080                              27s

$ kubectl describe pod -l app=catalog-api   (фрагмент: проби, envFrom, події)
Name:             catalog-api-5c8558c8d5-2wkzl
    Image:          catalog-api:v1
      Started:      Sun, 29 Nov 2026 12:00:27 +0200
    Ready:          True
    Liveness:   http-get http://:8080/health/live delay=0s timeout=2s period=10s #success=1 #failure=3
    Readiness:  http-get http://:8080/health/ready delay=0s timeout=5s period=10s #success=1 #failure=2
    Startup:    http-get http://:8080/health/startup delay=0s timeout=1s period=5s #success=1 #failure=36
    Environment Variables from:
      catalog-secrets  Secret     Optional: false
      /var/run/secrets/kubernetes.io/serviceaccount from kube-api-access-wfrt9 (ro)
  PodReadyToStartContainers   True 
  Ready                       True 
  ContainersReady             True 
  PodScheduled                True 
Events:
  Normal   Scheduled  27s               default-scheduler  Successfully assigned default/catalog-api-5c8558c8d5-2wkzl to docker-desktop
  Normal   Pulled     26s               kubelet            Container image "catalog-api:v1" already present on machine
  Normal   Created    25s               kubelet            Created container: catalog-api
  Normal   Started    25s               kubelet            Started container catalog-api
  Warning  Unhealthy  7s (x4 over 22s)  kubelet            Startup probe failed: Get "http://10.1.0.49:8080/health/startup": dial tcp 10.1.0.49:8080: connect: connection refused
Name:             catalog-api-5c8558c8d5-4fg7k
    Image:          catalog-api:v1
      Started:      Sun, 29 Nov 2026 12:00:27 +0200
    Ready:          True
    Liveness:   http-get http://:8080/health/live delay=0s timeout=2s period=10s #success=1 #failure=3
    Readiness:  http-get http://:8080/health/ready delay=0s timeout=5s period=10s #success=1 #failure=2
    Startup:    http-get http://:8080/health/startup delay=0s timeout=1s period=5s #success=1 #failure=36
    Environment Variables from:
      catalog-secrets  Secret     Optional: false
      /var/run/secrets/kubernetes.io/serviceaccount from kube-api-access-lw7xm (ro)
  PodReadyToStartContainers   True 
  Ready                       True 
  ContainersReady             True 
  PodScheduled                True 
Events:
  Normal   Scheduled  27s                default-scheduler  Successfully assigned default/catalog-api-5c8558c8d5-4fg7k to docker-desktop
  Normal   Pulled     26s                kubelet            Container image "catalog-api:v1" already present on machine
  Normal   Created    25s                kubelet            Created container: catalog-api
  Normal   Started    25s                kubelet            Started container catalog-api
  Warning  Unhealthy  12s (x3 over 22s)  kubelet            Startup probe failed: Get "http://10.1.0.50:8080/health/startup": dial tcp 10.1.0.50:8080: connect: connection refused

## Запит через port-forward: Gateway -> catalog-api
$ kubectl port-forward service/gateway 8080:80
GET http://localhost:8080/api/products без токена → 401
GET http://localhost:8080/api/products?page=1&pageSize=5 (Bearer, роль Admin) → 200 {
  "totalCount": 7,
  "items": [
    {
      "id": 5,
      "title": "Головоломка 2",
      "releaseYear": 2024
    },
    {
      "id": 1,
      "title": "Довбуш",
      "releaseYear": 2023
    },
    {
      "id": 3,
      "title": "Дюна: Частина друга",
      "releaseYear": 2024
    }
  ]
}
GET http://localhost:8080/api/movies/1 → 200 {
  "id": 1,
  "title": "Довбуш",
  "genres": [
    {
      "genreId": 3,
      "name": "Історичний",
      "slug": "historical",
      "isPrimary": true,
      "addedAt": "2026-09-01T00:00:00"
    },
    {
      "genreId": 2,
      "name": "Драма",
      "slug": "drama",
      "isPrimary": false,
      "addedAt": "2026-09-15T00:00:00"
    },
    {
      "genreId": 5,
      "name": "Пригоди",
      "slug": "adventure",
      "isPrimary": false,
      "addedAt": "2026-09-01T00:00:00"
    }
  ]
}

$ kubectl logs deploy/gateway | findstr catalog
[pod/gateway-5444b75b9b-bkldh/gateway] GET /api/products?page=1&pageSize=5 -> route products / cluster catalog (http://catalog-api/): 200 за 211 мс
[pod/gateway-5444b75b9b-bkldh/gateway] GET /api/movies/1 -> route movies / cluster catalog (http://catalog-api/): 200 за 192 мс

$ kubectl exec deploy/gateway -- printenv services__catalog-api__http__0
http://catalog-api

## Контрольна точка: видалення пода

$ kubectl delete pod catalog-api-5c8558c8d5-2wkzl --wait=false
pod "catalog-api-5c8558c8d5-2wkzl" deleted from default namespace

$ kubectl get pods -l app=catalog-api
NAME                           READY   STATUS    RESTARTS   AGE
catalog-api-5c8558c8d5-4fg7k   1/1     Running   0          33s
catalog-api-5c8558c8d5-8nhwz   0/1     Running   0          3s
catalog-api знову 2/2 Ready: true

$ kubectl get pods -l app=catalog-api
NAME                           READY   STATUS    RESTARTS   AGE
catalog-api-5c8558c8d5-4fg7k   1/1     Running   0          38s
catalog-api-5c8558c8d5-8nhwz   1/1     Running   0          8s

$ kubectl get rs -l app=catalog-api
NAME                     DESIRED   CURRENT   READY   AGE
catalog-api-5c8558c8d5   2         2         2       38s

## Контрольна точка: readiness при недоступній базі
До зупинки бази:
catalog-api-5c8558c8d5-4fg7k: ready=true restarts=0
catalog-api-5c8558c8d5-8nhwz: ready=true restarts=0

$ kubectl scale deploy/catalog-sql --replicas=0
deployment.apps/catalog-sql scaled

$ kubectl get pods -l app=catalog-api
NAME                           READY   STATUS    RESTARTS   AGE
catalog-api-5c8558c8d5-4fg7k   0/1     Running   0          90s
catalog-api-5c8558c8d5-8nhwz   0/1     Running   0          60s
Після зупинки бази:
catalog-api-5c8558c8d5-4fg7k: ready=false restarts=0
catalog-api-5c8558c8d5-8nhwz: ready=false restarts=0

$ kubectl get endpoints catalog-api
NAME          ENDPOINTS   AGE
catalog-api               90s
GET http://localhost:8080/api/products під час недоступної бази → 502 (Gateway не має Ready-подів catalog-api)

$ kubectl describe pod -l app=catalog-api | findstr probe
Warning  Unhealthy  6s (x3 over 17s)   kubelet            Readiness probe failed: HTTP probe failed with statuscode: 503
Warning  Unhealthy  1s (x3 over 11s)  kubelet            Readiness probe failed: HTTP probe failed with statuscode: 503
Ще через 25 с (liveness не перезапускає поди — RESTARTS не змінюється):
catalog-api-5c8558c8d5-4fg7k: ready=false restarts=0
catalog-api-5c8558c8d5-8nhwz: ready=false restarts=0

$ kubectl scale deploy/catalog-sql --replicas=1
deployment.apps/catalog-sql scaled
catalog-sql ready: true
catalog-api знову Ready: true
Після повернення бази:
catalog-api-5c8558c8d5-4fg7k: ready=true restarts=0
catalog-api-5c8558c8d5-8nhwz: ready=true restarts=0

$ kubectl get endpoints catalog-api
NAME          ENDPOINTS                                                  AGE
catalog-api   10.1.0.50:8081,10.1.0.53:8081,10.1.0.50:8080 + 1 more...   2m11s
GET http://localhost:8080/api/products після повернення бази → 200 {
  "totalCount": 7,
  "items": [
    {
      "id": 5,
      "title": "Головоломка 2",
      "releaseYear": 2024
    },
    {
      "id": 1,
      "title": "Довбуш",
      "releaseYear": 2023
    }
  ]
}

## Контрольна точка: зміна ConfigMap

$ kubectl patch configmap gateway-config --type merge -p "{\"data\":{\"DEMO_SETTING\":\"lab10-changed\"}}"
configmap/gateway-config patched
$ kubectl exec deploy/gateway -- printenv DEMO_SETTING   (до перезапуску)
command terminated with exit code 1      ← змінної ще немає: envFrom читається лише під час старту контейнера

$ kubectl rollout restart deploy/gateway
deployment.apps/gateway restarted

$ kubectl rollout status deploy/gateway --timeout=180s
Waiting for deployment "gateway" rollout to finish: 1 out of 2 new replicas have been updated...
Waiting for deployment "gateway" rollout to finish: 1 out of 2 new replicas have been updated...
Waiting for deployment "gateway" rollout to finish: 1 out of 2 new replicas have been updated...
Waiting for deployment "gateway" rollout to finish: 1 old replicas are pending termination...
Waiting for deployment "gateway" rollout to finish: 1 old replicas are pending termination...
deployment "gateway" successfully rolled out
$ kubectl exec deploy/gateway -- printenv DEMO_SETTING   (після rollout restart)
lab10-changed

$ kubectl patch configmap gateway-config --type json -p "[{\"op\":\"remove\",\"path\":\"/data/DEMO_SETTING\"}]"
configmap/gateway-config patched

## Контрольна точка: Secret — Base64, а не шифрування
$ kubectl get secret gateway-secrets -o yaml
apiVersion: v1
data:
  Jwt__SecretKey: MkZyN3IzME1j…(base64)
kind: Secret
metadata:
  name: gateway-secrets
  namespace: default
type: Opaque

base64 -d → 2Fr7…(64 симв.); збігається з ключем, переданим у kubectl create secret: true

$ kubectl get pods,services
NAME                               READY   STATUS      RESTARTS   AGE
pod/catalog-api-5c8558c8d5-4fg7k   1/1     Running     0          2m18s
pod/catalog-api-5c8558c8d5-8nhwz   1/1     Running     0          108s
pod/catalog-sql-7db75f7886-2vwqf   1/1     Running     0          22s
pod/gateway-5444b75b9b-qzbz7       0/1     Completed   0          2m18s
pod/gateway-748b974599-dv6s2       1/1     Running     0          3s
pod/gateway-748b974599-sbhvz       1/1     Running     0          5s

NAME                  TYPE        CLUSTER-IP       EXTERNAL-IP   PORT(S)           AGE
service/catalog-api   ClusterIP   10.102.10.190    <none>        80/TCP,8081/TCP   2m18s
service/catalog-sql   ClusterIP   10.100.63.173    <none>        1433/TCP          2m18s
service/gateway       ClusterIP   10.105.131.152   <none>        80/TCP            2m18s
service/kubernetes    ClusterIP   10.96.0.1        <none>        443/TCP           137m
