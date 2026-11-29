# Лаб. 10 — відповіді на контрольні питання

### 1. Яку задачу розв'язує Aspir8 (aspirate)? Які його переваги та недоліки порівняно з ручними маніфестами?

Aspirate перетворює модель застосунку з `AppHost` на набір Kubernetes-маніфестів. Він бере Aspire-маніфест (`dotnet run --publisher manifest`), збирає образи всіх проєктів через `dotnet publish /t:PublishContainer` і генерує kustomize-маніфести в `Platform.AppHost/aspirate-output`: Deployment, Service, ConfigMap і Secret для кожного ресурсу. Рядки підключення й паролі він шифрує паролем у `aspirate-state.json`.

**Переваги:**
* Одна команда розгортає всю платформу: 8 проєктів і 8 контейнерів інфраструктури.
* Залежності (`WithReference`) і адреси сервісів переносяться автоматично.
* Конфігурація не дублюється: джерело правди одне — `AppHost.cs`.

**Недоліки:**
* Маніфести «середні»: немає liveness / readiness-проб, `resources`, кількості реплік, PersistentVolume для баз.
* Не всі типи ресурсів підтримуються. Наприклад, `annotated.string` з Aspire 13 aspirate пропускає.
* Інструмент залежить від версії Aspire.
* Результат — шаблонний YAML, який все одно треба розуміти, щоб налагоджувати.

Ручні маніфести дають повний контроль (проби, ресурси, стратегія оновлення, томи), але їх більше писати й підтримувати.

### 2. Що таке Deployment і яка його основна функція? Чим Service відрізняється від Deployment?

**Deployment** — це контролер, який підтримує бажаний стан: задану кількість реплік пода з певним шаблоном (образ, змінні, проби). Через ReplicaSet він:
* створює поди;
* замінює впалі або видалені поди (у демонстрації `kubectl delete pod` новий под з'являється одразу);
* виконує rolling update і rollback.

**Service** нічого не запускає. Це стабільна мережева адреса (віртуальний IP і DNS-ім'я) для набору подів, які постійно змінюються. Deployment відповідає за те, *що працює*, а Service — за те, *як до цього достукатися*.

### 3. Як Service знаходить поди, на які направляє трафік? Які типи сервісів ви знаєте?

За **selector** лейблів. `selector: app: catalog-api` вибирає всі поди з лейблом `app=catalog-api`, які зараз у стані Ready. Їхні адреси Kubernetes записує в EndpointSlice сервісу, а kube-proxy розподіляє трафік між ними. Под, що не пройшов readiness, вилучається з endpoints, хоча продовжує працювати.

Типи сервісів:
* `ClusterIP` (за замовчуванням) — доступний лише всередині кластера; у нас catalog-api і gateway;
* `NodePort` — порт на кожному вузлі;
* `LoadBalancer` — зовнішній балансувальник хмари (Docker Desktop імітує його на localhost);
* `ExternalName` — CNAME на зовнішнє ім'я;
* headless (`clusterIP: None`) — DNS повертає адреси подів напряму (для StatefulSet).

### 4. Чим відрізняються liveness- і readiness-перевірки? Як Kubernetes реагує на збій кожної?

* **Liveness** (`/health/live`) відповідає на питання «чи живий процес?». У нас вона перевіряє лише сам процес, без залежностей. Збій → kubelet **перезапускає контейнер** (лічильник RESTARTS зростає).
* **Readiness** (`/health/ready`) відповідає на питання «чи може под зараз обслуговувати запити?». Вона перевіряє SQL Server, міграції й Redis. Збій → под лишається Running, але **вилучається з endpoints Service** і не отримує трафіку, доки перевірка знову не стане успішною.
* Є ще **startup** (`/health/startup`): поки вона не пройдена, liveness не виконується. Це захищає сервіс, який на старті чекає базу й застосовує міграції.

Тому liveness не повинна залежати від бази. Інакше коротка недоступність SQL Server перезапускала б усі поди, хоча перезапуск нічого не виправить. У демонстрації зупинка SQL Server (`kubectl scale deploy/catalog-sql --replicas=0`) переводить поди catalog-api в `0/1 READY`, а RESTARTS не змінюється.

### 5. У чому різниця між ConfigMap і Secret? Чому не можна зберігати паролі в ConfigMap?

Обидва об'єкти передають конфігурацію в под (`envFrom`, `env` або том), але:
* **ConfigMap** — для відкритих даних: адреси сервісів, середовище, рівні логування. Його вміст відкрито видно в `kubectl describe` і в YAML у репозиторії.
* **Secret** — для чутливих даних: рядки підключення, паролі, ключ підпису JWT.

Для Secret діють окремі механізми захисту:
* окремі права RBAC (читання Secret можна заборонити тим, хто бачить ConfigMap);
* значення не виводяться в `describe`;
* у Secret можна ввімкнути шифрування в etcd і підключати зовнішні сховища;
* kubelet тримає змонтовані Secret у tmpfs, а не на диску.

Пароль у ConfigMap бачать усі, хто має доступ до конфігурації, і він потрапляє в git. Тому Secrets ми створюємо командою `kubectl create secret generic … --from-literal`, і значень немає в YAML у репозиторії.

Варто пам'ятати: за замовчуванням Secret лише закодований у **Base64**, а не зашифрований (`kubectl get secret gateway-secrets -o yaml` → `base64 -d`).

### 6. Як відбувається service discovery у Kubernetes?

Через вбудований DNS (CoreDNS). Кожен Service отримує ім'я `<service>.<namespace>.svc.cluster.local`. У тому ж namespace достатньо короткого імені: `http://catalog-api`.

1. Под звертається за ім'ям.
2. DNS повертає ClusterIP сервісу.
3. kube-proxy спрямовує з'єднання на один із Ready-подів за selector.

IP-адреси подів ніде не прописуються: поди перестворюються з новими адресами, а ім'я й ClusterIP сервісу лишаються незмінними. Також для кожного сервісу kubelet додає змінні оточення `CATALOG_API_SERVICE_HOST` і `CATALOG_API_SERVICE_PORT`, але DNS — основний механізм.

### 7. Чому код Gateway не потрібно змінювати при переході з Aspire на Kubernetes?

Gateway шукає сервіси через Microsoft.Extensions.ServiceDiscovery. Адреса кластера YARP — логічне ім'я `http://catalog-api`. Його резолвер спершу шукає конфігурацію `services:catalog-api:http:0`, а якщо її немає — передає ім'я в DNS.

* Під Aspire цю конфігурацію задавав AppHost змінними `services__catalog-api__http__0`.
* У Kubernetes ті самі змінні дає ConfigMap `gateway-config` (`http://catalog-api` — DNS-ім'я Service).

Змінюється лише джерело значень, тож код і `appsettings.json` Gateway лишаються тими самими. Так само ключ JWT читається з `Jwt:SecretKey`, а береться з Secret (`Jwt__SecretKey`).

### 8. Що означає imagePullPolicy: IfNotPresent і чому це важливо для локальної розробки?

Kubelet тягне образ з реєстру **лише тоді, коли його ще немає на вузлі**.

Docker Desktop (kubeadm) використовує той самий Docker Engine, де `docker build` зібрав `catalog-api:v1` і `gateway:v1`. Тому кластер бачить ці образи одразу, без публікації в реєстр.

З політикою `Always` (а для тегу `latest` вона діє за замовчуванням) kubelet спробував би завантажити `catalog-api:v1` з Docker Hub і отримав би `ErrImagePull`. Через це в Deployment явно вказано `IfNotPresent`, а образам дано конкретний тег (`v1`, у aspirate — `lab10`). Наслідок: після перезбирання образу з тим самим тегом поди треба перезапустити (`kubectl rollout restart`).

### 9. Опишіть шлях запиту від користувача до мікросервісу в Kubernetes (з урахуванням port-forward)

1. `curl http://localhost:8080/api/products` на комп'ютері.
2. `kubectl port-forward service/gateway 8080:80` слухає localhost:8080 і тунелює з'єднання через API-сервер Kubernetes до kubelet. Kubelet передає його в **один под** gateway на targetPort 8080. Port-forward вибирає под один раз, на старті, і не балансує.
3. Gateway (YARP) перевіряє JWT (ключ із Secret `gateway-secrets`) і зіставляє маршрут `/api/products/**` з кластером `catalog`. Шлях він переписує на `/api/movies`.
4. Адресу `http://catalog-api` дає ConfigMap. CoreDNS резолвить її в ClusterIP Service `catalog-api`, порт 80.
5. kube-proxy спрямовує з'єднання на один із Ready-подів catalog-api (за лейблом `app=catalog-api`), порт 8080.
6. catalog-api знову валідує JWT і перевіряє `products:read`. Потім читає фільми з SQL Server за DNS-ім'ям `catalog-sql` (рядок підключення з Secret `catalog-secrets`).
7. Відповідь повертається тим самим шляхом.
