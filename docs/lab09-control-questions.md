# Лаб. 09 — відповіді на контрольні питання

### 1. Яка різниця між access token та refresh token? Чому access token має короткий lifetime?

Access token — це «пропуск» до API: сервіс перевіряє його підпис і строк дії локально, без звернення до сервера автентифікації, і пропускає запит. Refresh token до API не надсилається. Він потрібен лише для того, щоб отримати нову пару токенів у Auth Service, коли access token закінчився.

Access token не можна відкликати до кінця його строку: сервіси його не перепитують. Тому строк короткий: у нас 15 хв (`Jwt:AccessTokenMinutes`). Якщо такий токен вкрадуть, ним користуватимуться щонайбільше 15 хвилин. Ролі й permissions, що змінилися, теж потрапляють у новий токен не пізніше ніж через 15 хв.

Refresh token живе 7 днів, але лежить у БД (тільки його SHA-256 хеш), тому його можна відкликати будь-коли: `revoke-token`, `logout`, скидання пароля.

### 2. Чому refresh token зберігається у HttpOnly cookie замість localStorage?

Будь-який JavaScript на сторінці може прочитати `localStorage`, тому одна XSS-вразливість віддає зловмиснику довгоживучий токен. Cookie з прапорцем `HttpOnly` скриптам недоступна: браузер лише сам додає її до запиту.

Наші додаткові обмеження:
* `SameSite=Strict` — cookie не надсилається з чужих сайтів (захист від CSRF);
* `Path=/auth` — cookie йде лише на endpoints автентифікації, не на кожен запит до API;
* `Secure` — для HTTPS.

Access token повертається в тілі відповіді й живе в пам'яті клієнта.

### 3. Що таке token rotation і навіщо відкликати старий refresh token при створенні нового?

Rotation означає, що кожне використання refresh token відкликає його і видає новий: у записі старого токена заповнюються `RevokedAt` і `ReplacedByTokenHash`. Отже, кожен refresh token одноразовий.

Якщо вкрадений токен уже використано, легітимний клієнт (або зловмисник) пізніше пред'явить вже відкликаний токен. Auth Service розпізнає таке повторне використання (reuse detection) і відкликає **всі** активні токени користувача. Це видно в [demo-auth.md](lab09/demo-auth.md): запит зі старим токеном дає 401, і після нього новий токен теж не працює. Без rotation вкрадений refresh token діяв би весь свій строк — 7 днів.

### 4. Яка різниця між Authentication та Authorization?

* **Authentication** відповідає на питання «хто ти?». Це перевірка особи: пароль у `/auth/login` або на сторінці IdentityServer / Keycloak, а в сервісах — перевірка підпису, issuer, audience і строку JWT (`AddJwtBearer`). Результат — `ClaimsPrincipal`. Помилка — **401**.
* **Authorization** відповідає на питання «що тобі можна?». Це рішення на основі claims: `[Authorize(Roles = "Admin")]`, scope-політики, `[RequirePermission("orders:delete")]`, перевірка власника ресурсу. Помилка — **403**.

У матриці ([lab09/matrix.md](lab09/matrix.md)) запит без токена завжди дає 401, а запит із валідним токеном, але без потрібного permission, — 403.

### 5. Що таке OAuth 2.0 Authorization Code Flow і коли його використовувати?

Flow для входу **користувача** через сторонній сервер авторизації:

1. Клієнт перенаправляє браузер на `/connect/authorize` (`client_id`, `redirect_uri`, `scope`, `state`).
2. Користувач вводить пароль **на сторінці IdP** (Quickstart UI IdentityServer, сторінка входу Keycloak), а не в клієнтському застосунку.
3. IdP повертає на `redirect_uri` одноразовий короткоживучий `code`.
4. Клієнт по back-channel обмінює `code` на токени (`/connect/token`). Конфіденційний клієнт при цьому додає `client_secret`.

Flow використовують у вебзастосунках, SPA і мобільних застосунках (SPA і мобільні — разом із PKCE), а також у Postman і Swagger UI. Пароль не потрапляє до клієнта, а токени не проходять через адресний рядок браузера. У нас так працюють клієнти `postman` (confidential) і `swagger` (public + PKCE) в IdentityServer та `orders.postman` / `orders.swagger` у Keycloak.

### 6. Що таке OAuth 2.0 Client Credentials Flow і для чого він потрібен?

Flow «сервіс до сервісу» без користувача. Клієнт сам автентифікується через `client_id` + `client_secret` і отримує токен для заданих scopes.

У токені немає `sub`, бо в ньому немає користувача: є лише `client_id`, `scope` і `aud` ([jwt-client-credentials.json](lab09/jwt-client-credentials.json)). У нас так `Platform.Aggregator` (клієнт `aggregator_service`) звертається до booking-, catalog- і reviews-api. `Duende.AccessTokenManagement` кешує токен до кінця його строку і додає його до кожного gRPC- та HTTP-виклику.

Права сервісу задаються лише scopes. `orders_api` дає читання, тому `POST /api/bookings` з цим токеном отримує 403.

### 7. Що таке PKCE і чому він обов'язковий для public clients?

PKCE (Proof Key for Code Exchange):

1. Клієнт генерує випадковий `code_verifier`.
2. В `/authorize` він надсилає `code_challenge = BASE64URL(SHA256(code_verifier))`.
3. В обміні коду на токен він надсилає сам `code_verifier`.
4. Сервер перевіряє, що хеш збігається.

Public client (SPA, Swagger UI, мобільний застосунок) не може зберігати `client_secret` в таємниці. Без PKCE будь-хто, хто перехопив `code` (через історію браузера, лог або шкідливий застосунок з тим самим redirect URI), обміняв би його на токен. З PKCE перехопленого коду недостатньо: потрібен `code_verifier`, який не покидав клієнта.

У IdentityServer клієнт `swagger` має `RequirePkce = true` і `RequireClientSecret = false`. Запит без `code_challenge` відхиляється, як і обмін із неправильним `code_verifier` ([demo-is.md](lab09/demo-is.md)). У Keycloak для `orders.swagger` задано `PkceCodeChallengeMethod = S256`.

### 8. Яка різниця між roles та permissions? Коли використовувати кожен?

**Роль** — це посада або група людей (`admin`, `manager`, `user`, `guest`), набір прав «оптом». **Permission** — це конкретна дозволена дія над ресурсом (`orders:update`, `payments:refund`).

* Ролі зручні для управління людьми: призначити, зняти, побачити в Admin Console. Їх мало, і вони стабільні.
* Permissions зручні для коду: endpoint перевіряє одну конкретну дію і не знає, які ролі її мають.

Якщо змінюється бізнес-правило (наприклад, manager тепер може видаляти замовлення), змінюється лише mapping ролі на permission у Keycloak (у нас — `PermissionMatrix.cs` + `pulumi up`). Код сервісу при цьому не перезбирається.

Перевірку ролей (`[Authorize(Roles = "Admin")]`) доречно використовувати там, де права справді збігаються з роллю: адміністрування користувачів в Auth Service. Permissions підходять для бізнес-endpoints, як у таблицях 3.3.1–3.3.3.

### 9. Як працює розподілена авторизація: ролі в Keycloak, permissions у мікросервісах?

1. Keycloak зберігає ролі користувачів. На кожному Resource Server Keycloak також зберігає scopes і Permission Policies — правила виду «scope `orders:update` дозволено ролям admin і manager».
2. Клієнт отримує access token, а потім RPT для конкретного Resource Server (`grant_type=uma-ticket`, `audience=orders-api`). Keycloak оцінює політики і кладе дозволені scopes у claim `authorization.permissions`.
3. Gateway перевіряє підпис токена і пропускає запит.
4. Мікросервіс сам, **локально**, перевіряє токен і шукає в ньому потрібний permission (`[RequirePermission]` → `PermissionAuthorizationHandler`). До Keycloak він не звертається.

Таким чином, рішення «кому що можна» належить Identity Provider, а виконання цього рішення — кожному сервісу.

### 10. Чому JWT токен містить усі permissions для офлайн-валідації?

Інакше кожен запит до кожного сервісу потребував би виклику Keycloak («чи можна користувачу X дію Y?»). Це додавало б затримку, створювало навантаження на IdP і робило б Keycloak єдиною точкою відмови: його недоступність зупинила б усю платформу.

Підписаний JWT самодостатній. Сервіс перевіряє підпис публічним ключем realm (JWKS кешується) і читає permissions з токена, тому може працювати без мережевих викликів.

Ціна цього рішення — затримка змін: відкликані права діють до кінця строку токена. Тому строк короткий (15 хв).

У нас permissions потрапляють у токен двома способами. Protocol mapper додає claim `permissions` до звичайного access token, тож один токен покриває всі сервіси. RPT (`authorization.permissions`) містить permissions лише одного Resource Server і тому не роздувається permissions інших сервісів.

### 11. Що таке OpenID Connect і як він розширює OAuth 2.0?

OAuth 2.0 — протокол **делегування доступу**: клієнт отримує access token для API, але OAuth не визначає, хто саме користувач. OpenID Connect — шар **автентифікації** поверх OAuth 2.0. Він додає:
* scope `openid` та стандартні scopes `profile`, `email`;
* **ID token** — JWT про користувача (`sub`, `name`, `email`, `auth_time`, `nonce`) для клієнта, а не для API;
* endpoint `userinfo`;
* discovery-документ `/.well-known/openid-configuration` (адреси endpoints, підтримувані flows, JWKS);
* стандартизований logout.

Discovery-документ і використовують наші сервіси: за `Authority` вони самі знаходять ключі IdentityServer і Keycloak.

### 12. Навіщо використовувати Infrastructure as Code (Pulumi) для provisioning Identity Provider?

Конфігурація Keycloak — це десятки взаємопов'язаних об'єктів: у нас 83 ресурси (realm, ролі, clients, scopes, resources, policies, permissions, mappers, users). Налаштовувати їх вручну в Admin Console повільно, легко помилитися і неможливо відтворити.

Pulumi дає:
* **відтворюваність**: `pulumi up` створює ідентичний realm на будь-якому середовищі, а `destroy` + `up` повністю його перестворює;
* **перегляд змін**: `pulumi preview` показує diff до застосування;
* **історію змін** через Git і code review для прав доступу;
* **секрети** в зашифрованій конфігурації стеку;
* **логіку мовою C#**: матриця прав описана один раз у `PermissionMatrix.cs`, з неї циклом генеруються policies і permissions; однакові clients створює factory.

### 13. Як API Gateway взаємодіє з Identity Provider у мікросервісній архітектурі?

Gateway — перша лінія захисту. Він не видає токени, але:
* валідує JWT усіх трьох IdP (ключі отримує з discovery / JWKS) і відсікає запити без валідного токена з 401 ще до звернення до сервісу (`AuthorizationPolicy: default` на маршрутах);
* пропускає анонімно лише `/auth/**` (login, register тощо);
* форвардить заголовок `Authorization` далі, щоб сервіси самі перевіряли permissions (defence in depth);
* додає `X-User-Id` / `X-User-Name` з перевіреного токена й видаляє ці заголовки, якщо їх підробив клієнт (варіант А).

Самі токени клієнт отримує безпосередньо в IdP (Auth Service — через маршрут Gateway `/auth`).

### 14. Чому один endpoint може дозволити роль manager, а інший — заборонити?

Тому що авторизація прив'язана до **дії**, а не до сервісу чи ролі загалом.

Manager керує замовленнями, тому має `orders:read`, `orders:update` і `orders:approve`: `PUT /orders/{id}` і `POST /orders/{id}/approve` дають 200 і 204. Видалення — незворотна операція, тому `orders:delete` надано лише admin, і `DELETE /orders/{id}` для manager дає 403. Платежі — найчутливіший ресурс: `payments-api` видає permissions лише admin.

Кожен endpoint вимагає свого permission (`[RequirePermission]`), а Keycloak видає ролі лише ті permissions, які дозволяють її політики. Тому в межах одного сервісу відповіді різняться (див. рядки `orders` у матриці).

### 15. Що таке Resource Server у Keycloak і чим він відрізняється від Client?

**Client** — застосунок, який **отримує** токени від імені користувача або себе: Postman, Swagger UI, BFF, Aggregator. Він має flows, redirect URIs і, можливо, secret.

**Resource Server** — API, яке **захищають** токени. У Keycloak це теж client, але з увімкненими Authorization Services. На ньому описуються:
* authorization scopes (`orders:read` …);
* resources;
* policies (хто: роль, група, користувач);
* permissions (яким policies дозволено які scopes).

Keycloak оцінює ці правила, коли видає RPT з `audience = orders-api`. Тобто Client запитує доступ, а Resource Server визначає модель прав і отримує результат у токені.
