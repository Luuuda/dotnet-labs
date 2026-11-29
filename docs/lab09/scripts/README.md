# Скрипти демонстрації Лаб. 09

Node.js 18+ (вбудований `fetch`), платформа запущена (`dotnet run --project Platform.AppHost --launch-profile http`).

| Скрипт | Що перевіряє | Результат |
|---|---|---|
| `demo-auth.js` | Частина 1: register → verify email → login → refresh rotation / reuse detection → revoke / logout → change / forgot / reset password → lockout → ролі User / Admin; запити через Gateway | `demo-auth.md` |
| `demo-is.js` | Частина 2: discovery, Client Credentials (`aggregator_service`), Authorization Code (`postman`, вхід alice / bob через Quickstart UI), public client `swagger` без PKCE і з PKCE | `demo-is.md` |
| `demo-kc.js` | Частина 3: токени Keycloak, RPT для кожного Resource Server, приклад john.manager, фактична матриця кодів | `demo-kc.md`, `matrix.md` |

```powershell
node demo-auth.js
node demo-is.js
cd ..\..\..\infra\keycloak; pulumi stack output --json --show-secrets > $env:TEMP\stack.json; cd -
$env:STACK_OUTPUT = "$env:TEMP\stack.json"; node demo-kc.js
```

Паролі й client secrets скрипти читають з user secrets AppHost (`Parameters:*`) і з outputs стеку Pulumi; у репозиторії їх немає.
