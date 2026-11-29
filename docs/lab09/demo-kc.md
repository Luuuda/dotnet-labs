# Лаб. 09 — Частина 3: Keycloak + Pulumi (realm DevRealmDrivers)

### pulumi stack output (без секретів) {
  "RealmUrl": "http://localhost:8080/realms/DevRealmDrivers",
  "AdminConsoleUrl": "http://localhost:8080/admin/master/console/#/DevRealmDrivers",
  "ClientIds": {
    "aggregator": "aggregator",
    "orders-api": "orders-api",
    "orders.bff": "orders.bff",
    "orders.postman": "orders.postman",
    "orders.swagger": "orders.swagger",
    "payments-api": "payments-api",
    "products-api": "products-api"
  },
  "Users": [
    "alice (admin)",
    "bob (manager)",
    "john.manager (manager)",
    "carol (user)",
    "dave (guest)"
  ]
}

Required actions (паролі вже змінено попереднім запуском): {
  "alice": [],
  "bob": [],
  "carol": [],
  "dave": []
}

Паролі тестових користувачів встановлено постійними (перший вхід / зміна пароля).

### Декодований звичайний access token Keycloak (bob, manager) {
  "exp": 1795937042,
  "iat": 1795936142,
  "jti": "onrtro:f5794d51-207e-ecfc-5e77-e6fa600f2ec6",
  "iss": "http://localhost:8080/realms/DevRealmDrivers",
  "aud": [
    "payments-api",
    "products-api",
    "orders-api",
    "reviews-api",
    "account"
  ],
  "sub": "95c572f9-592d-4314-a16a-872364d14311",
  "typ": "Bearer",
  "azp": "orders.postman",
  "sid": "X6oq8hYKjGHR6N1SEldkDkre",
  "acr": "1",
  "realm_access": {
    "roles": [
      "manager",
      "offline_access",
      "default-roles-devrealmdrivers",
      "uma_authorization"
    ]
  },
  "resource_access": {
    "account": {
      "roles": [
        "manage-account",
        "manage-account-links",
        "view-profile"
      ]
    }
  },
  "scope": "openid profile reviews_mgmt products_mgmt payments_mgmt orders_mgmt email",
  "email_verified": true,
  "permissions": [
    "orders:read",
    "products:read",
    "products:update",
    "orders:update",
    "orders:approve",
    "products:publish"
  ],
  "roles": [
    "manager",
    "offline_access",
    "default-roles-devrealmdrivers",
    "uma_authorization"
  ],
  "name": "Bob Manager",
  "preferred_username": "bob",
  "given_name": "Bob",
  "family_name": "Manager",
  "email": "bob@cinema.local"
}

### Декодований RPT bob (manager) для orders-api — authorization.permissions {
  "exp": 1795937043,
  "iat": 1795936143,
  "jti": "ntrtna:e56a1ce6-1b8e-cc63-b191-ef927ae2f87d",
  "iss": "http://localhost:8080/realms/DevRealmDrivers",
  "aud": "orders-api",
  "sub": "95c572f9-592d-4314-a16a-872364d14311",
  "typ": "Bearer",
  "azp": "orders.postman",
  "sid": "X6oq8hYKjGHR6N1SEldkDkre",
  "acr": "1",
  "realm_access": {
    "roles": [
      "manager",
      "offline_access",
      "default-roles-devrealmdrivers",
      "uma_authorization"
    ]
  },
  "resource_access": {
    "account": {
      "roles": [
        "manage-account",
        "manage-account-links",
        "view-profile"
      ]
    }
  },
  "authorization": {
    "permissions": [
      {
        "scopes": [
          "orders:read",
          "orders:approve",
          "orders:update"
        ],
        "rsid": "f8f99a0b-3b24-4700-a604-6b98cf115584",
        "rsname": "orders-api"
      }
    ]
  },
  "scope": "profile email",
  "email_verified": true,
  "name": "Bob Manager",
  "preferred_username": "bob",
  "given_name": "Bob",
  "family_name": "Manager",
  "email": "bob@cinema.local"
}

### RPT bob (manager) для products-api — permissions {
  "permissions": [
    {
      "scopes": [
        "products:read",
        "products:update",
        "products:publish"
      ],
      "rsid": "88e3ba0e-ec3f-4fec-9a45-620205af69bd",
      "rsname": "products-api"
    }
  ]
}

### Запит RPT для payments-api (permissions лише admin) {
  "alice": 200,
  "bob": 403,
  "carol": 403,
  "dave": 403
}

### RPT alice (admin) для payments-api {
  "permissions": [
    {
      "scopes": [
        "payments:process",
        "payments:refund",
        "payments:read"
      ],
      "rsid": "f6e2b587-b160-4408-b997-5bdf2131c04d",
      "rsname": "payments-api"
    }
  ]
}

### john.manager: authorization.permissions для orders-api {
  "permissions": [
    {
      "scopes": [
        "orders:read",
        "orders:approve",
        "orders:update"
      ],
      "rsid": "f8f99a0b-3b24-4700-a604-6b98cf115584",
      "rsname": "orders-api"
    }
  ]
}

### john.manager GET /api/bookings (orders:read є в токені)
→ HTTP 200

### john.manager DELETE /api/bookings/123 (orders:delete немає)
→ HTTP 403

### Claim permissions у звичайному access token (protocol mapper) {
  "alice": [
    "payments:process",
    "products:create",
    "products:update",
    "orders:delete",
    "orders:approve",
    "orders:read",
    "products:read",
    "payments:refund",
    "orders:create",
    "orders:update",
    "products:publish",
    "payments:read",
    "products:delete"
  ],
  "bob": [
    "orders:read",
    "products:read",
    "products:update",
    "orders:update",
    "orders:approve",
    "products:publish"
  ],
  "carol": [
    "orders:read",
    "products:read",
    "orders:create"
  ],
  "dave": [
    "products:read"
  ]
}

### bob (manager), звичайний токен з claim permissions: PUT /api/bookings/{id}
→ HTTP 200

### bob (manager), звичайний токен: DELETE /api/bookings/{id} (orders:delete немає)
→ HTTP 403

### guest GET /api/movies/{id} неопублікованого фільму (лише публічні товари)
→ HTTP 404

### manager GET /api/movies/{id} неопублікованого фільму
→ HTTP 200

### guest GET /api/movies/{id} після публікації
→ HTTP 200

### Фактична матриця HTTP-кодів (Gateway :5000, токени Keycloak / RPT)

| endpoint | без токена | admin | manager | user | guest |
|---|---|---|---|---|---|
| `GET /api/bookings` | 401 | 200 | 200 | 200 | 403 |
| `POST /api/bookings` | 401 | 201 | 403 | 201 | 403 |
| `PUT /api/bookings/{id}` | 401 | 200 | 200 | 403 | 403 |
| `POST /api/bookings/{id}/approve` | 401 | 204 | 204 | 403 | 403 |
| `DELETE /api/bookings/{id}` | 401 | 204 | 403 | 403 | 403 |
| `GET /api/movies` | 401 | 200 | 200 | 200 | 200 |
| `POST /api/movies` | 401 | 201 | 403 | 403 | 403 |
| `PUT /api/movies/{id}` | 401 | 200 | 200 | 403 | 403 |
| `POST /api/movies/{id}/publish` | 401 | 200 | 200 | 403 | 403 |
| `DELETE /api/movies/{id}` | 401 | 204 | 403 | 403 | 403 |
| `GET /api/payments` | 401 | 200 | 403 | 403 | 403 |
| `POST /api/payments/process` | 401 | 201 | 403 | 403 | 403 |
| `POST /api/payments/refund` | 401 | 200 | 403 | 403 | 403 |
