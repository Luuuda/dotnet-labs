// Лаб. 09, Частина 3: Keycloak (realm DevRealmDrivers з Pulumi) — permission-based доступ і фактична матриця кодів
const fs = require('fs');
const { secret, http, decode, log, step, save } = require('./common9');
const KC = 'http://localhost:8080', R = 'DevRealmDrivers';
const B = 'http://localhost:5180', C = 'http://localhost:5280';   // setup напряму в сервіси; матриця — через Gateway :5000
// outputs стеку з секретами: cd infra/keycloak && pulumi stack output --json --show-secrets > <файл>; шлях — змінна STACK_OUTPUT
const stack = JSON.parse(fs.readFileSync(process.env.STACK_OUTPUT || 'stack-secrets.json', 'utf8'));
const PM = 'orders.postman', PM_SECRET = stack.ClientSecrets['orders.postman'], USER_PW = 'Lab09!Pass';
const ROLES = { alice: 'admin', bob: 'manager', carol: 'user', dave: 'guest' };

const tokenFor = async (username, password = USER_PW) => http('POST', `${KC}/realms/${R}/protocol/openid-connect/token`,
  { form: { grant_type: 'password', client_id: PM, client_secret: PM_SECRET, username, password, scope: 'openid' } });
// RPT: Keycloak оцінює Permission Policies Resource Server-а і кладе дозволені scopes у claim authorization.permissions
const rpt = (accessToken, audience) => http('POST', `${KC}/realms/${R}/protocol/openid-connect/token`,
  { token: accessToken, form: { grant_type: 'urn:ietf:params:oauth:grant-type:uma-ticket', audience } });

(async () => {
  log('# Лаб. 09 — Частина 3: Keycloak + Pulumi (realm DevRealmDrivers)');
  log('\n### pulumi stack output (без секретів)', { RealmUrl: stack.RealmUrl, AdminConsoleUrl: stack.AdminConsoleUrl, ClientIds: stack.ClientIds, Users: stack.Users });

  // ---- перший вхід: тимчасові паролі з Pulumi → обов'язкова зміна (робимо через Admin API) ----
  const admin = (await http('POST', `${KC}/realms/master/protocol/openid-connect/token`,
    { form: { grant_type: 'password', client_id: 'admin-cli', username: 'admin', password: secret('keycloak-password') } })).body.access_token;
  const users = (await http('GET', `${KC}/admin/realms/${R}/users?max=50`, { token: admin })).body;
  // Pulumi створює користувачів з тимчасовими паролями (temporaryPasswords=true): при першому вході Keycloak вимагає
  // змінити пароль. Для автоматизованої перевірки задаємо постійний пароль через Admin API (аналог «першого входу»).
  const required = Object.fromEntries(users.filter(u => ROLES[u.username]).map(u => [u.username, u.requiredActions]));
  log(Object.values(required).some(a => a.length) ? '\nRequired actions після pulumi up:' : '\nRequired actions (паролі вже змінено попереднім запуском):', required);
  for (const u of users.filter(u => ROLES[u.username] || u.username === 'john.manager'))
    await http('PUT', `${KC}/admin/realms/${R}/users/${u.id}/reset-password`, { token: admin, body: { type: 'password', value: USER_PW, temporary: false } });
  log('\nПаролі тестових користувачів встановлено постійними (перший вхід / зміна пароля).');

  const tokens = {};
  for (const [u, role] of Object.entries(ROLES)) {
    const at = (await tokenFor(u)).body.access_token;
    tokens[u] = { plain: at };
    for (const rs of ['orders-api', 'products-api', 'payments-api']) {
      const x = await rpt(at, rs);
      tokens[u][rs] = x.status === 200 ? x.body.access_token : at;     // без жодного permission Keycloak відмовляє (403) → звичайний токен
      tokens[u][rs + ':status'] = x.status;
    }
  }
  log('\n### Декодований звичайний access token Keycloak (bob, manager)', decode(tokens.bob.plain).payload);
  log('\n### Декодований RPT bob (manager) для orders-api — authorization.permissions', decode(tokens.bob['orders-api']).payload);
  log('\n### RPT bob (manager) для products-api — permissions', decode(tokens.bob['products-api']).payload.authorization);
  log('\n### Запит RPT для payments-api (permissions лише admin)', Object.fromEntries(Object.keys(ROLES).map(u => [u, tokens[u]['payments-api:status']])));
  log('\n### RPT alice (admin) для payments-api', decode(tokens.alice['payments-api']).payload.authorization);

  // ---- підготовка даних (admin) ----
  const A = tokens.alice;
  // після pulumi destroy/up у realm нові ключі: перший запит змушує JwtBearer сервісу перечитати JWKS (RefreshOnIssuerKeyNotFound)
  for (const [url, rs] of [[`${B}/api/customers?page=1&pageSize=1`, 'orders-api'], [`${C}/api/movies?page=1&pageSize=1`, 'products-api'],
    ['http://localhost:5480/api/payments', 'payments-api'], ['/api/bookings?page=1&pageSize=1', 'orders-api'], ['/api/movies?page=1&pageSize=1', 'products-api'], ['/api/payments', 'payments-api']])
    await http('GET', url, { token: A[rs] });
  await new Promise(r => setTimeout(r, 1500));
  const customers = (await http('GET', `${B}/api/customers?page=1&pageSize=5`, { token: A['orders-api'] })).body;
  const customerId = (customers.items || customers)[0].id;
  const screenings = (await http('GET', `${B}/api/screenings`, { token: A['orders-api'] })).body;
  const taken = new Set();
  async function freeSeat() {
    for (const sc of screenings.slice(-6)) {
      const map = (await http('GET', `${B}/api/screenings/${sc.id}/seats`, { token: A['orders-api'] })).body;
      const busy = new Set((map.occupied || []).map(o => `${sc.id}:${o.row}:${o.seat}`));
      for (let row = map.rowsCount; row >= 1; row--) for (let seat = map.seatsPerRow; seat >= 1; seat--) {
        const k = `${sc.id}:${row}:${seat}`;
        if (!busy.has(k) && !taken.has(k)) { taken.add(k); return { screeningId: sc.id, row, seat }; }
      }
    }
    throw new Error('no free seat');
  }
  const bookingBody = async () => { const f = await freeSeat(); return { customerId, screeningId: f.screeningId, seats: [{ row: f.row, seat: f.seat }], channel: 'Web', comment: 'lab09 matrix' }; };
  async function newBooking() {
    for (let i = 0; i < 5; i++) {
      const res = await http('POST', `${B}/api/bookings`, { token: A['orders-api'], body: await bookingBody() });
      if (res.status === 201) return res.body.id;
    }
    throw new Error('booking create failed');
  }
  async function newMovie() {
    const res = await http('POST', `${C}/api/movies`, { token: A['products-api'], body: { title: 'Lab09 ' + Date.now(), releaseYear: 2026, durationMinutes: 100, ageRating: '12+', genres: [] } });
    return res.body;
  }
  const payment = (await http('POST', '/api/payments/process', { token: A['payments-api'], body: { bookingId: 1, amount: 150, currency: 'UAH' } })).body;

  // ---- матриця ----
  const rows = [];
  const cell = async (label, rs, fn) => {
    const row = { endpoint: label };
    row['без токена'] = (await fn(null)).status;
    for (const [u, role] of Object.entries(ROLES)) row[role] = (await fn(tokens[u][rs])).status;
    rows.push(row);
  };
  const perRole = async (make) => { const m = {}; for (const u of [null, ...Object.keys(ROLES)]) m[u] = await make(); return m; };
  const by = (m, t) => m[Object.keys(ROLES).find(u => Object.values(tokens[u]).includes(t)) ?? null];

  const putB = await perRole(newBooking), apprB = await perRole(newBooking), delB = await perRole(async () => {
    const id = await newBooking(); await http('POST', `${B}/api/bookings/${id}/cancel`, { token: A['orders-api'], body: { reason: 'lab09' } }); return id; });
  await cell('GET /api/bookings', 'orders-api', t => http('GET', '/api/bookings?page=1&pageSize=5', { token: t }));
  await cell('POST /api/bookings', 'orders-api', async t => http('POST', '/api/bookings', { token: t, body: await bookingBody() }));
  await cell('PUT /api/bookings/{id}', 'orders-api', t => http('PUT', `/api/bookings/${by(putB, t)}`, { token: t, body: { contactEmail: 'matrix@cinema.local', comment: 'updated' } }));
  await cell('POST /api/bookings/{id}/approve', 'orders-api', t => http('POST', `/api/bookings/${by(apprB, t)}/approve`, { token: t }));
  await cell('DELETE /api/bookings/{id}', 'orders-api', t => http('DELETE', `/api/bookings/${by(delB, t)}`, { token: t }));

  const putM = await perRole(newMovie), pubM = await perRole(newMovie), delM = await perRole(newMovie);
  await cell('GET /api/movies', 'products-api', t => http('GET', '/api/movies?page=1&pageSize=5', { token: t }));
  await cell('POST /api/movies', 'products-api', t => http('POST', '/api/movies', { token: t, body: { title: 'Matrix ' + Date.now(), releaseYear: 2026, durationMinutes: 90, ageRating: '6+', genres: [] } }));
  await cell('PUT /api/movies/{id}', 'products-api', t => { const m = by(putM, t); return http('PUT', `/api/movies/${m.id}`, { token: t, body: { title: m.title + ' (upd)', releaseYear: 2026, durationMinutes: 101, ageRating: '12+', genres: [], rowVersion: m.rowVersion } }); });
  await cell('POST /api/movies/{id}/publish', 'products-api', t => http('POST', `/api/movies/${by(pubM, t).id}/publish`, { token: t }));
  await cell('DELETE /api/movies/{id}', 'products-api', t => http('DELETE', `/api/movies/${by(delM, t).id}`, { token: t }));

  await cell('GET /api/payments', 'payments-api', t => http('GET', '/api/payments', { token: t }));
  await cell('POST /api/payments/process', 'payments-api', t => http('POST', '/api/payments/process', { token: t, body: { bookingId: 2, amount: 100, currency: 'UAH' } }));
  await cell('POST /api/payments/refund', 'payments-api', t => http('POST', '/api/payments/refund', { token: t, body: { paymentId: payment.id, reason: 'lab09' } }));

  // приклад з методички: john.manager — GET /orders дозволено, DELETE /orders/123 заборонено (403, а не 500)
  const john = (await tokenFor('john.manager')).body.access_token;
  const johnRpt = (await rpt(john, 'orders-api')).body.access_token;
  log('\n### john.manager: authorization.permissions для orders-api', decode(johnRpt).payload.authorization);
  let j = await http('GET', '/api/bookings?page=1&pageSize=1', { token: johnRpt });
  step('john.manager GET /api/bookings (orders:read є в токені)', j);
  j = await http('DELETE', '/api/bookings/123', { token: johnRpt });
  step('john.manager DELETE /api/bookings/123 (orders:delete немає)', j);

  // protocol mapper permissions: звичайний access token (без RPT) теж містить усі permissions користувача
  log('\n### Claim permissions у звичайному access token (protocol mapper)', Object.fromEntries(Object.keys(ROLES).map(u => [u, decode(tokens[u].plain).payload.permissions || []])));
  const bobPut = await newBooking(), bobDel = await newBooking();
  await http('POST', `${B}/api/bookings/${bobDel}/cancel`, { token: A['orders-api'], body: { reason: 'lab09' } });
  j = await http('PUT', `/api/bookings/${bobPut}`, { token: tokens.bob.plain, body: { contactEmail: 'bob@cinema.local', comment: 'plain token' } });
  step('bob (manager), звичайний токен з claim permissions: PUT /api/bookings/{id}', j);
  j = await http('DELETE', `/api/bookings/${bobDel}`, { token: tokens.bob.plain });
  step('bob (manager), звичайний токен: DELETE /api/bookings/{id} (orders:delete немає)', j);

  // guest: products:read «лише публічні товари»
  const draft = await newMovie();
  j = await http('GET', `/api/movies/${draft.id}`, { token: tokens.dave.plain });
  step('guest GET /api/movies/{id} неопублікованого фільму (лише публічні товари)', j);
  j = await http('GET', `/api/movies/${draft.id}`, { token: tokens.bob.plain });
  step('manager GET /api/movies/{id} неопублікованого фільму', j);
  await http('POST', `/api/movies/${draft.id}/publish`, { token: tokens.bob.plain });
  j = await http('GET', `/api/movies/${draft.id}`, { token: tokens.dave.plain });
  step('guest GET /api/movies/{id} після публікації', j);

  const cols = ['endpoint', 'без токена', 'admin', 'manager', 'user', 'guest'];
  const md = ['| ' + cols.join(' | ') + ' |', '|' + cols.map(() => '---').join('|') + '|', ...rows.map(r => '| ' + cols.map(c => c === 'endpoint' ? '`' + r[c] + '`' : r[c]).join(' | ') + ' |')].join('\n');
  log('\n### Фактична матриця HTTP-кодів (Gateway :5000, токени Keycloak / RPT)\n\n' + md);
  fs.writeFileSync('matrix.md', md + '\n', 'utf8');
  save('demo-kc.md');
})().catch(e => { log('ERROR ' + e.stack); save('demo-kc.md'); });
