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
