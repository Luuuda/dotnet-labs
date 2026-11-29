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

Required actions після pulumi up: {
  "alice": [
    "UPDATE_PASSWORD"
  ],
  "bob": [
    "UPDATE_PASSWORD"
  ],
  "carol": [
    "UPDATE_PASSWORD"
  ],
  "dave": [
    "UPDATE_PASSWORD"
  ]
}

Паролі тестових користувачів встановлено постійними (перший вхід / зміна пароля).

### Декодований звичайний access token Keycloak (bob, manager) {
  "exp": 1795909924,
  "iat": 1795909024,
  "jti": "onrtro:73f03bfe-2ed3-a516-487a-fb681c990a68",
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
  "sid": "HZJKneQGOSVL_VK5ioAw-_Z4",
  "acr": "1",
  "realm_access": {
    "roles": [
      "manager",
