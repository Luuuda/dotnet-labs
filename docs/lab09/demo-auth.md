# Лаб. 09 — Частина 1: Auth Service (через Gateway http://localhost:5000)
Користувач: olena025117

### POST /auth/register
→ HTTP 201
{
  "id": "4d9b6445-0dfd-43ed-af33-512c4ffbfb75",
  "userName": "olena025117",
  "email": "olena025117@cinema.local",
  "emailConfirmed": false,
  "fullName": "Олена Тестова",
  "phoneNumber": null,
  "createdAt": "2026-11-28T23:37:05.189638Z",
  "lastLoginAt": null,
  "lockoutEnd": null,
  "roles": [
    "User"
  ]
}

### POST /auth/register — слабкий пароль (правила Identity)
→ HTTP 400
{
  "Password": [
    "The field Password must be a string with a minimum length of 8 and a maximum length of 128."
  ]
}

### POST /auth/login ДО підтвердження email (вхід заблоковано)
→ HTTP 403
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Email не підтверджено",
  "status": 403,
  "detail": "Підтвердьте email (POST /auth/verify-ema…",
  "traceId": "00-09f4253059898fa7818299a0b76ad9b9-23609722dcf130e9-01"
}

Лист підтвердження (mock email service): {
  "subject": "Cinema: підтвердіть email",
  "to": "olena025117@cinema.local",
  "body": "Вітаємо, olena025117! Підтвердіть email (посилання діє 24 год, одноразове):\nhttp://localhost:5000/verify-email?userId=4d…"
}

### POST /auth/resend-verification
→ HTTP 200
{
  "message": "Якщо email зареєстровано й не підтверджено, лист надіслано повторно"
}

### POST /auth/verify-email
→ HTTP 200
{
  "message": "Email підтверджено, тепер можна увійти"
}

### POST /auth/verify-email — недійсний токен
→ HTTP 400
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Email уже підтверджено — токен більше не діє",
  "status": 400,
  "traceId": "00-85e81a2b62f6a877bfc4c8da08946ba8-636e674da00dc0c3-01"
}

### POST /auth/login
→ HTTP 200
{
  "accessToken": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJ…",
  "tokenType": "Bearer",
  "expiresAt": "2026-11-28T23:52:05.407785Z",
  "expiresIn": 899,
  "user": {
    "id": "4d9b6445-0dfd-43ed-af33-512c4ffbfb75",
    "userName": "olena025117",
    "email": "olena025117@cinema.local",
    "emailConfirmed": true,
    "fullName": "Олена Тестова",
    "phoneNumber": null,
    "createdAt": "2026-11-28T23:37:05.189638",
    "lastLoginAt": "2026-11-28T23:37:05.3965355Z",
    "lockoutEnd": null,
    "roles": [
      "User"
    ]
  },
  "setCookie": [
    "refresh_token=…; expires=Sat, 05 Dec 2026 23:37:05 GMT; path=/auth; samesite=strict; httponly"
  ]
}

Декодований access token (Auth Service): {
  "header": {
    "alg": "HS256",
    "typ": "JWT"
  },
  "payload": {
    "sub": "4d9b6445-0dfd-43ed-af33-512c4ffbfb75",
    "unique_name": "olena025117",
    "email": "olena025117@cinema.local",
    "jti": "c41acffc230e4692b8de553f1ce16aff",
    "role": "User",
    "nbf": 1795909025,
    "exp": 1795909925,
    "iss": "cinema-auth-service",
    "aud": "cinema-platform"
  }
}
Час життя: 15 хв

### GET /users/{id} — власний профіль
→ HTTP 200
{
  "id": "4d9b6445-0dfd-43ed-af33-512c4ffbfb75",
  "userName": "olena025117",
  "email": "olena025117@cinema.local",
  "emailConfirmed": true,
  "fullName": "Олена Тестова",
  "phoneNumber": null,
  "createdAt": "2026-11-28T23:37:05.189638",
  "lastLoginAt": "2026-11-28T23:37:05.3965355",
  "lockoutEnd": null,
  "roles": [
    "User"
  ]
}

### GET /users — роль User (лише Admin)
→ HTTP 403

### GET /users без токена
→ HTTP 401

### GET /api/bookings з токеном Auth Service (Gateway → booking-api, власні замовлення)
→ HTTP 200
{
  "totalCount": 0
}

### GET /api/bookings без токена (Gateway)
→ HTTP 401

### DELETE /api/bookings/1 роль User (orders:delete лише Admin)
→ HTTP 403

### POST /auth/refresh-token (cookie) — ротація: нова пара токенів
→ HTTP 200
{
  "accessToken": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJ…",
  "newCookie": true
}

### POST /auth/refresh-token СТАРИМ токеном — reuse detection (відкликаються всі)
→ HTTP 401
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Refresh token відкликано",
  "status": 401,
  "traceId": "00-8029b6244d8e2ec99c007a062da919d1-5ea80ab2b52e31bf-01"
}

### POST /auth/refresh-token новим токеном після reuse — теж відкликаний
→ HTTP 401
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Refresh token відкликано",
  "status": 401,
  "traceId": "00-5a0b81350a042bdde82de34f223f0cf1-6699b2fc1358e89d-01"
}

### GET /users/{id}/refresh-tokens — історія сесій
→ HTTP 200
[
  {
    "isActive": false,
    "replaced": false,
    "revokedReason": "Повторне використання відкликаного refresh token"
  },
  {
    "isActive": false,
    "replaced": true,
    "revokedReason": "Замінено новим (rotation)"
  }
]

### POST /auth/revoke-token
→ HTTP 200
{
  "message": "Refresh token відкликано"
}

### POST /auth/refresh-token після revoke
→ HTTP 401
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Refresh token відкликано",
  "status": 401,
  "traceId": "00-cb2a5d792602a23758a92c66b99ee0f8-009a8c5350ee75dd-01"
}

### POST /auth/logout
→ HTTP 200
{
  "body": {
    "message": "Вихід виконано, refresh token відкликано"
  },
  "setCookie": [
    "refresh_token=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/auth; samesite=strict; httponly"
  ]
}

### POST /auth/change-password — невірний поточний пароль
→ HTTP 400
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": {
    "PasswordMismatch": [
      "Incorrect password."
    ]
  },
  "traceId": "00-9cde39f5e47d191a34978c1d448c77ff-2400c4acf9d949cb-01"
}

### POST /auth/change-password
→ HTTP 200
{
  "message": "Пароль змінено; усі сеанси завершено — увійдіть знову"
}

### POST /auth/forgot-password
→ HTTP 200
{
  "message": "Якщо email зареєстровано, лист для скидання пароля надіслано"
}

### POST /auth/reset-password
→ HTTP 200
{
  "message": "Пароль змінено; відкликано активних сеансів: 1. Увійдіть з новим паролем"
}

### POST /auth/reset-password — той самий токен удруге (одноразовий)
→ HTTP 400
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Недійсний або прострочений токен скидання пароля",
  "status": 400,
  "traceId": "00-7589c8efe747bdea6750c2a19b834a07-17bfefd2eae85321-01"
}

### POST /auth/refresh-token сесії до скидання пароля (відкликано)
→ HTTP 401
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Refresh token відкликано",
  "status": 401,
  "traceId": "00-1b2aec63e55bef7e297a59a81977ffbd-df0f7dc1038060e8-01"
}

### POST /auth/login з новим паролем
→ HTTP 200
{
  "user": "olena025117"
}

### 5 невдалих спроб входу → lockout
→ HTTP 403
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Обліковий запис тимчасово заблоковано пі…",
  "status": 403,
  "traceId": "00-49c781d63d343d632465d1e5ca546d96-ca231528ec5b9b37-01"
}

### POST /auth/login правильним паролем під час lockout
→ HTTP 403
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Обліковий запис тимчасово заблоковано пі…",
  "status": 403,
  "traceId": "00-bf9bcf7c5b08d5d65e22eba5d7796ba8-df1b54dc213aeb82-01"
}

### POST /auth/login — admin (сідінг ролей User/Admin)
→ HTTP 200
{
  "roles": [
    "User",
    "Admin"
  ]
}

Декодований access token адміністратора (Auth Service): {
  "sub": "b922fa7d-f563-4920-bdd0-e7b439f79b35",
  "unique_name": "admin",
  "email": "admin@cinema.local",
  "jti": "97f9b3efb9464544ae9cd8bfb3e80d3f",
  "role": [
    "User",
    "Admin"
  ],
  "nbf": 1795909027,
  "exp": 1795909927,
  "iss": "cinema-auth-service",
  "aud": "cinema-platform"
}

### GET /users — Admin
→ HTTP 200
{
  "totalCount": 6
}

### POST /users/{id}/roles — Admin призначає роль
→ HTTP 200
{
  "0": "User",
  "1": "Admin"
}

### DELETE /users/{id}/roles/Admin
→ HTTP 204

### GET /api/bookings — Admin бачить усі замовлення
→ HTTP 200
{
  "totalCount": 120
}

### GET /api/payments — Admin (Gateway → payments-api)
→ HTTP 200

### GET /api/aggregator/movies/1/full — Gateway → Aggregator (Client Credentials до сервісів)
→ HTTP 200
[
  "movieId",
  "movie",
  "screenings",
  "opinion",
  "warnings"
]
