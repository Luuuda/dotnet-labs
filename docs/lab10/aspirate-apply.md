# Лаб. 10 — Частина 1: платформа в Kubernetes після aspirate apply

$ kubectl config current-context
docker-desktop

$ kubectl get nodes
NAME             STATUS   ROLES           AGE   VERSION
docker-desktop   Ready    control-plane   52m   v1.34.1

$ kubectl get pods,services -o wide
NAME                                  READY   STATUS    RESTARTS   AGE     IP          NODE             NOMINATED NODE   READINESS GATES
pod/aggregator-6b77bc6597-w77kv       1/1     Running   0          2m52s   10.1.0.38   docker-desktop   <none>           <none>
pod/auth-api-859c748bd9-qmt8b         1/1     Running   0          2m52s   10.1.0.35   docker-desktop   <none>           <none>
pod/booking-api-c6679c69b-r7jm6       1/1     Running   0          2m52s   10.1.0.34   docker-desktop   <none>           <none>
pod/catalog-api-69bfb87fb-fbkrn       1/1     Running   0          2m51s   10.1.0.37   docker-desktop   <none>           <none>
pod/gateway-6cc44d5f89-c78lw          1/1     Running   0          2m51s   10.1.0.36   docker-desktop   <none>           <none>
pod/identityserver-545985c797-wj86v   1/1     Running   0          2m51s   10.1.0.39   docker-desktop   <none>           <none>
pod/identityserver-sql-0              1/1     Running   0          2m51s   10.1.0.41   docker-desktop   <none>           <none>
pod/keycloak-0                        1/1     Running   0          2m51s   10.1.0.43   docker-desktop   <none>           <none>
pod/messaging-0                       1/1     Running   0          2m51s   10.1.0.42   docker-desktop   <none>           <none>
pod/mongo-0                           1/1     Running   0          2m51s   10.1.0.46   docker-desktop   <none>           <none>
pod/payments-api-5b456778d7-6rv4t     1/1     Running   0          2m51s   10.1.0.40   docker-desktop   <none>           <none>
pod/redis-0                           1/1     Running   0          2m51s   10.1.0.45   docker-desktop   <none>           <none>
pod/reviews-api-854bd6bb88-7mxcz      1/1     Running   0          2m51s   10.1.0.44   docker-desktop   <none>           <none>
pod/sql-0                             1/1     Running   0          2m51s   10.1.0.47   docker-desktop   <none>           <none>

NAME                         TYPE        CLUSTER-IP       EXTERNAL-IP   PORT(S)              AGE     SELECTOR
service/aggregator           ClusterIP   10.97.137.203    <none>        8080/TCP             2m52s   app=aggregator
service/auth-api             ClusterIP   10.96.166.193    <none>        8080/TCP             2m52s   app=auth-api
service/booking-api          ClusterIP   10.111.27.112    <none>        5181/TCP,5180/TCP    2m52s   app=booking-api
service/catalog-api          ClusterIP   10.111.123.134   <none>        5281/TCP,5280/TCP    2m52s   app=catalog-api
service/gateway              ClusterIP   10.98.9.61       <none>        8080/TCP             2m52s   app=gateway
service/identityserver       ClusterIP   10.101.26.210    <none>        8080/TCP             2m52s   app=identityserver
service/identityserver-sql   ClusterIP   10.110.107.5     <none>        1433/TCP             2m52s   app=identityserver-sql
service/keycloak             ClusterIP   10.107.255.116   <none>        8080/TCP,9000/TCP    2m52s   app=keycloak
service/kubernetes           ClusterIP   10.96.0.1        <none>        443/TCP              52m     <none>
service/messaging            ClusterIP   10.96.248.202    <none>        5672/TCP,15672/TCP   2m52s   app=messaging
service/mongo                ClusterIP   10.103.213.7     <none>        27017/TCP            2m52s   app=mongo
service/payments-api         ClusterIP   10.106.217.117   <none>        8080/TCP             2m52s   app=payments-api
service/redis                ClusterIP   10.107.96.174    <none>        6379/TCP             2m52s   app=redis
service/reviews-api          ClusterIP   10.96.130.106    <none>        5381/TCP,5380/TCP    2m52s   app=reviews-api
service/sql                  ClusterIP   10.109.240.116   <none>        1433/TCP             2m52s   app=sql

$ kubectl get deployments,statefulsets,configmaps,secrets,pvc
NAME                             READY   UP-TO-DATE   AVAILABLE   AGE
deployment.apps/aggregator       1/1     1            1           2m52s
deployment.apps/auth-api         1/1     1            1           2m52s
deployment.apps/booking-api      1/1     1            1           2m52s
deployment.apps/catalog-api      1/1     1            1           2m52s
deployment.apps/gateway          1/1     1            1           2m52s
deployment.apps/identityserver   1/1     1            1           2m51s
deployment.apps/payments-api     1/1     1            1           2m51s
deployment.apps/reviews-api      1/1     1            1           2m51s

NAME                                  READY   AGE
statefulset.apps/identityserver-sql   1/1     2m51s
statefulset.apps/keycloak             1/1     2m51s
statefulset.apps/messaging            1/1     2m51s
statefulset.apps/mongo                1/1     2m51s
statefulset.apps/redis                1/1     2m51s
statefulset.apps/sql                  1/1     2m51s

NAME                               DATA   AGE
configmap/aggregator-env           14     2m52s
configmap/auth-api-env             5      2m52s
configmap/booking-api-env          9      2m52s
configmap/catalog-api-env          9      2m52s
configmap/gateway-env              16     2m52s
configmap/identityserver-env       6      2m52s
configmap/identityserver-sql-env   1      2m52s
configmap/keycloak-env             3      2m52s
configmap/kube-root-ca.crt         1      52m
configmap/messaging-env            1      2m52s
configmap/mongo-env                1      2m52s
configmap/payments-api-env         7      2m52s
configmap/redis-env                0      2m52s
configmap/reviews-api-env          10     2m52s
configmap/sql-env                  1      2m52s

NAME                                  TYPE     DATA   AGE
secret/aggregator-extra-secrets       Opaque   2      2m52s
secret/aggregator-secrets             Opaque   1      2m52s
secret/auth-api-extra-secrets         Opaque   2      2m52s
secret/auth-api-secrets               Opaque   1      2m52s
secret/booking-api-extra-secrets      Opaque   1      2m52s
secret/booking-api-secrets            Opaque   3      2m52s
secret/catalog-api-extra-secrets      Opaque   1      2m52s
secret/catalog-api-secrets            Opaque   3      2m52s
secret/gateway-extra-secrets          Opaque   1      2m52s
secret/identityserver-extra-secrets   Opaque   1      2m52s
secret/identityserver-secrets         Opaque   1      2m52s
secret/identityserver-sql-secrets     Opaque   1      2m52s
secret/keycloak-extra-secrets         Opaque   1      2m52s
secret/messaging-extra-secrets        Opaque   1      2m52s
secret/mongo-extra-secrets            Opaque   1      2m52s
secret/payments-api-extra-secrets     Opaque   1      2m52s
secret/redis-extra-secrets            Opaque   1      2m52s
secret/reviews-api-extra-secrets      Opaque   1      2m52s
secret/reviews-api-secrets            Opaque   3      2m52s
secret/sql-secrets                    Opaque   1      2m52s

NAME                                                                                 STATUS   VOLUME                                     CAPACITY   ACCESS MODES   STORAGECLASS   VOLUMEATTRIBUTESCLASS   AGE
persistentvolumeclaim/cinema-platform-identityserver-sql-data-identityserver-sql-0   Bound    pvc-275aaa19-8be2-477c-8d9c-877138711a6c   1Gi        RWO            hostpath       <unset>                 2m51s
persistentvolumeclaim/cinema-platform-keycloak-data-keycloak-0                       Bound    pvc-5395f0bd-972e-4cb4-accc-613e8f6c0e8b   1Gi        RWO            hostpath       <unset>                 2m51s
persistentvolumeclaim/cinema-platform-mongo-data-mongo-0                             Bound    pvc-9df3eead-995d-4252-b85e-dc4a2312762a   1Gi        RWO            hostpath       <unset>                 2m51s
persistentvolumeclaim/cinema-platform-rabbitmq-data-messaging-0                      Bound    pvc-ea344e0a-a11b-49fe-9e5e-af2208510cdb   1Gi        RWO            hostpath       <unset>                 2m51s
persistentvolumeclaim/cinema-platform-redis-data-redis-0                             Bound    pvc-23cb4013-88d6-4ec9-b617-fc9ae61b1f7b   1Gi        RWO            hostpath       <unset>                 2m51s
persistentvolumeclaim/cinema-platform-sql-data-sql-0                                 Bound    pvc-5b6d78d7-af2f-4400-9d75-73ab653dbcd5   1Gi        RWO            hostpath       <unset>                 2m51s

## Логи (останні 300 рядків кожного сервісу): попередження й помилки
- identityserver: рядків з помилками 2; повідомлень про старт 2
    {"@t":"2026-11-29T08:35:04.4274494Z","@mt":"You do not have a valid license key for the Duende software. This is allowed for development and testing scenarios. If you are running in production you are required to have a 
    {"@t":"2026-11-29T08:35:22.6407054Z","@mt":"{Operation}: залежність ще недоступна (спроба {Attempt}/{Attempts}: {Error}), повтор через {Delay} с","@l":"Warning","Operation":"Міграції й сідінг IdentityServer","Attempt":1,
- auth-api: рядків з помилками 1; повідомлень про старт 2
    {"@t":"2026-11-29T08:35:21.7139860Z","@mt":"{Operation}: залежність ще недоступна (спроба {Attempt}/{Attempts}: {Error}), повтор через {Delay} с","@l":"Warning","Operation":"Міграції й сідінг Identity","Attempt":1,"Attem
- booking-api: рядків з помилками 3; повідомлень про старт 3
    {"@t":"2026-11-29T08:35:18.8644370Z","@mt":"{Operation}: залежність ще недоступна (спроба {Attempt}/{Attempts}: {Error}), повтор через {Delay} с","@l":"Warning","Operation":"Ініціалізація бази бронювань","Attempt":1,"Att
    {"@t":"2026-11-29T08:35:26.7259759Z","@mt":"{Operation}: залежність ще недоступна (спроба {Attempt}/{Attempts}: {Error}), повтор через {Delay} с","@l":"Warning","Operation":"Ініціалізація бази бронювань","Attempt":2,"Att
    {"@t":"2026-11-29T08:35:31.7335814Z","@mt":"{Operation}: залежність ще недоступна (спроба {Attempt}/{Attempts}: {Error}), повтор через {Delay} с","@l":"Warning","Operation":"Ініціалізація бази бронювань","Attempt":3,"Att
- catalog-api: рядків з помилками 1; повідомлень про старт 3
    {"@t":"2026-11-29T08:35:20.9394050Z","@mt":"{Operation}: залежність ще недоступна (спроба {Attempt}/{Attempts}: {Error}), повтор через {Delay} с","@l":"Warning","Operation":"Міграції каталогу","Attempt":1,"Attempts":30,"
- reviews-api: рядків з помилками 12; повідомлень про старт 13
    {"@t":"2026-11-29T08:35:07.3154503Z","@mt":"{ErrorMessage}","@l":"Error","@x":"StackExchange.Redis.RedisConnectionException: UnableToConnect on redis:6379/Subscription, Initializing/NotStarted, last: NONE, origin: BeginC
    {"@t":"2026-11-29T08:35:07.3152931Z","@mt":"{ErrorMessage}","@l":"Error","@x":"StackExchange.Redis.RedisConnectionException: UnableToConnect on redis:6379/Interactive, Initializing/NotStarted, last: NONE, origin: BeginCo
    {"@t":"2026-11-29T08:35:07.3210652Z","@mt":"{ErrorMessage}","@l":"Error","@x":"StackExchange.Redis.RedisConnectionException: UnableToConnect on redis:6379/Interactive, Initializing/NotStarted, last: NONE, origin: BeginCo
- payments-api: рядків з помилками 0; повідомлень про старт 2
- aggregator: рядків з помилками 13; повідомлень про старт 14
    {"@t":"2026-11-29T08:35:04.8498387Z","@mt":"{ErrorMessage}","@l":"Error","@x":"StackExchange.Redis.RedisConnectionException: UnableToConnect on redis:6379/Subscription, Initializing/NotStarted, last: NONE, origin: BeginC
    {"@t":"2026-11-29T08:35:04.8590174Z","@mt":"{ErrorMessage}","@l":"Error","@x":"StackExchange.Redis.RedisConnectionException: UnableToConnect on redis:6379/Interactive, Initializing/NotStarted, last: NONE, origin: BeginCo
    {"@t":"2026-11-29T08:35:04.8682629Z","@mt":"Connection failed: {EndPoint} ({ConnectionType}, {FailureType}): {ErrorMessage}","@l":"Error","@x":"StackExchange.Redis.RedisConnectionException: UnableToConnect on redis:6379/
- gateway: рядків з помилками 0; повідомлень про старт 2

## Gateway через port-forward
$ kubectl port-forward service/gateway 8080:8080

GET http://localhost:8080/api/products без токена → 401
POST http://localhost:8080/auth/login (admin, Auth Service у кластері) → 200
GET http://localhost:8080/api/products?page=1&pageSize=3 → 200 {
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
GET http://localhost:8080/api/bookings?page=1&pageSize=2 → 200 [
  "items",
  "page",
  "pageSize",
  "totalCount",
  "totalPages"
]
GET http://localhost:8080/api/reviews?page=1&pageSize=2 → 200 [
  "items",
  "totalCount",
  "page",
  "pageSize",
  "totalPages",
  "hasNext",
  "hasPrevious"
]
GET http://localhost:8080/api/aggregator/movies/1/full → 200 [
  "movieId",
  "screenings",
  "warnings"
]
GET http://localhost:8080/api/payments → 200 []

$ kubectl logs deploy/gateway | findstr catalog
{"@t":"2026-11-29T08:37:54.8314024Z","@mt":"{Method} {Path} від {ClientIp} -> route {Route} / cluster {Cluster} ({Destination}): {StatusCode} за {ElapsedMs} мс, {ResponseBytes} байт","@tr":"380b2bfa139c5d204cb57d9d5daa2029","@sp":"e0233cfa6103d3ee","Method":"G

$ kubectl get pods
NAME                              READY   STATUS    RESTARTS   AGE
aggregator-6b77bc6597-w77kv       1/1     Running   0          3m1s
auth-api-859c748bd9-qmt8b         1/1     Running   0          3m1s
booking-api-c6679c69b-r7jm6       1/1     Running   0          3m1s
catalog-api-69bfb87fb-fbkrn       1/1     Running   0          3m
gateway-6cc44d5f89-c78lw          1/1     Running   0          3m
identityserver-545985c797-wj86v   1/1     Running   0          3m
identityserver-sql-0              1/1     Running   0          3m
keycloak-0                        1/1     Running   0          3m
messaging-0                       1/1     Running   0          3m
mongo-0                           1/1     Running   0          3m
payments-api-5b456778d7-6rv4t     1/1     Running   0          3m
redis-0                           1/1     Running   0          3m
reviews-api-854bd6bb88-7mxcz      1/1     Running   0          3m
sql-0                             1/1     Running   0          3m
