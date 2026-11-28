# Лаб. 09 — Частина 2: Duende IdentityServer (http://localhost:5010)

### Discovery document {
  "issuer": "http://localhost:5010",
  "token_endpoint": "http://localhost:5010/connect/token",
  "scopes_supported": [
    "openid",
    "profile",
    "email",
    "roles",
    "orders_api",
    "orders.read",
    "orders.write",
    "products_api",
    "products.read",
    "products.write",
    "reviews_api",
    "payments_api",
    "offline_access"
  ],
  "grant_types_supported": [
    "authorization_code",
    "client_credentials",
    "refresh_token",
    "implicit",
    "password",
    "urn:ietf:params:oauth:grant-type:device_code",
    "urn:openid:params:grant-type:ciba"
  ],
  "code_challenge_methods_supported": [
    "plain",
    "S256"
  ]
}

### POST /connect/token — Client Credentials (aggregator_service)
→ HTTP 200
{
  "token_type": "Bearer",
  "expires_in": 900,
  "scope": "orders_api products_api"
}

Декодований Client Credentials token (немає sub — токен сервісу, не користувача): {
  "header": {
    "alg": "RS256",
    "kid": "2BE7FD0C8E5F377BB165A79A04DC7CE9",
    "typ": "at+jwt"
  },
  "payload": {
    "iss": "http://localhost:5010",
    "nbf": 1795909029,
    "iat": 1795909029,
    "exp": 1795909929,
    "aud": [
      "orders_api",
      "products_api"
    ],
    "scope": [
      "orders_api",
      "products_api"
    ],
    "client_id": "aggregator_service",
    "jti": "5A446FF8AFB25583096D8997EE22B869"
  }
}

### POST /connect/token — неправильний client_secret
→ HTTP 400
{
  "error": "invalid_client"
}

### POST /connect/token — scope, не дозволений клієнту (payments_api)
→ HTTP 400
{
  "error": "invalid_scope"
}

### GET booking-api /api/bookings з CC-токеном (scope orders_api → orders.read)
→ HTTP 200
{
  "totalCount": 120
}

### POST booking-api /api/bookings з CC-токеном (немає orders.write)
→ HTTP 403

### GET payments-api з CC-токеном (audience не payments_api)
→ HTTP 401

### GET Gateway → Aggregator /movies/1/full (Aggregator сам бере CC-токен для gRPC)
→ HTTP 200
[
  "movieId",
  "movie",
  "screenings",
  "opinion",
  "warnings"
]

### Authorization Code (postman): alice увійшов через UI IdentityServer → code=09F84DFA50A9…

### POST /connect/token (authorization_code, alice)
→ HTTP 200
{
  "token_type": "Bearer",
  "expires_in": 900,
  "scope": "openid profile email roles orders.read orders.write products.read offline_access",
  "refresh_token": true,
  "id_token": true
}

Декодований access token IdentityServer (alice, роль admin): {
  "iss": "http://localhost:5010",
  "nbf": 1795909029,
  "iat": 1795909029,
  "exp": 1795909929,
  "aud": [
    "orders_api",
    "products_api"
  ],
  "scope": [
    "openid",
    "profile",
    "email",
    "roles",
    "orders.read",
    "orders.write",
    "products.read",
    "offline_access"
  ],
  "amr": [
    "pwd"
  ],
  "client_id": "postman",
  "sub": "aa8c037f-a05e-4393-9abb-7e036031d054",
  "auth_time": 1795909029,
  "idp": "local",
  "email": "alice@cinema.local",
  "name": "Alice Smith",
  "role": "admin",
  "sid": "AF709FC90571B741A8A23748E939152F",
  "jti": "0F9F7F666CEEC42C8AF31182D9AF17DF"
}

### GET /connect/userinfo
→ HTTP 200
{
  "sub": "aa8c037f-a05e-4393-9abb-7e036031d054",
  "email": "alice@cinema.local",
  "name": "Alice Smith",
  "role": "admin",
  "preferred_username": "alice",
  "email_verified": true
}

### GET booking-api /api/bookings (alice)
→ HTTP 200
{
  "totalCount": 120
}

### DELETE booking-api /api/bookings/999999 (alice, scope orders.write)
→ HTTP 404

### GET payments-api /api/payments (alice: у токені немає audience payments_api)
→ HTTP 401

### Authorization Code (postman): bob увійшов через UI IdentityServer → code=3B63FAC191AF…

### POST /connect/token (authorization_code, bob)
→ HTTP 200
{
  "token_type": "Bearer",
  "expires_in": 900,
  "scope": "openid profile email roles orders.read orders.write products.read offline_access",
  "refresh_token": true,
  "id_token": true
}

Декодований access token IdentityServer (bob, роль user): {
  "iss": "http://localhost:5010",
  "nbf": 1795909029,
  "iat": 1795909029,
  "exp": 1795909929,
  "aud": [
    "orders_api",
    "products_api"
  ],
  "scope": [
    "openid",
    "profile",
    "email",
    "roles",
    "orders.read",
    "orders.write",
    "products.read",
    "offline_access"
  ],
  "amr": [
    "pwd"
  ],
  "client_id": "postman",
  "sub": "a4e60851-5705-4e0f-a247-aec95c8b866e",
  "auth_time": 1795909029,
  "idp": "local",
  "email": "bob@cinema.local",
  "name": "Bob Smith",
  "role": "user",
  "sid": "5BB352735EBE8539258814FD30BEE07E",
  "jti": "9B2A199E43404B97B69DEC06DC6D14AA"
}

### GET /connect/userinfo
→ HTTP 200
{
  "sub": "a4e60851-5705-4e0f-a247-aec95c8b866e",
  "email": "bob@cinema.local",
  "name": "Bob Smith",
  "role": "user",
  "preferred_username": "bob",
  "email_verified": true
}

### GET booking-api /api/bookings (bob)
→ HTTP 200
{
  "totalCount": 0
}

### DELETE booking-api /api/bookings/999999 (bob, scope orders.write)
→ HTTP 404

### GET payments-api /api/payments (bob: у токені немає audience payments_api)
→ HTTP 401

### swagger без PKCE (RequirePkce = true) → IdentityServer відмовляє {
  "error": "redirect",
  "location": "http://localhost:5010/home/error?errorId=CfDJ8LrJQcCnZsBPohSdVdSudQP4aivTZtNVgBUVLoLYbDo__4M74vbrLKiCkIDL0zXBMenmoA5xPHO"
}

### POST /connect/token swagger — неправильний code_verifier
→ HTTP 400
{
  "error": "invalid_grant"
}

### POST /connect/token swagger + PKCE (без client_secret)
→ HTTP 200
{
  "scope": "openid profile orders_api",
  "expires_in": 900
}
