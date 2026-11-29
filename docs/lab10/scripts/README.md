# Скрипти демонстрації Лаб. 10

Node.js 18+, `kubectl` з контекстом `docker-desktop`.

| Скрипт | Що робить | Результат |
|---|---|---|
| `aspirate-check.js <тека> <aspirate-output/auth-api/.auth-api.extra.secrets>` | після `aspirate apply`: поди, сервіси, ConfigMap / Secret / PVC, помилки в логах кожного сервісу, port-forward до Gateway, вхід admin в Auth Service, `/api/products` та інші маршрути | `docs/lab10/aspirate-apply.md` |
| `manual-deploy.js <корінь репозиторію> <тека>` | `docker build` за власними Dockerfile, `kubectl create secret`, `kubectl apply` маніфестів `deploy/k8s`, запит Gateway → catalog-api, видалення пода, readiness при зупиненій базі, зміна ConfigMap + `rollout restart`, Base64 у Secret | `docs/lab10/manual-deploy.md` |
| `show-products.js` | port-forward до Gateway і `/api/products` з JWT (для знімка екрана) | `screenshots/02`, `03` |
| `demo-probes.js` | видалення пода і поведінка readiness (для знімка екрана) | `screenshots/04` |

Секрети скрипти читають із user secrets AppHost і з Secret у кластері; у вивід потрапляють лише замасковані значення.
