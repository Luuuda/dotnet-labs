// Лаб. 09, Частина 1: Auth Service (ASP.NET Identity + JWT) — усі виклики через API Gateway :5000
const { sleep, secret, http, decode, log, step, save } = require('./common9');
const short = b => (typeof b === 'object' && b) ? Object.fromEntries(Object.entries(b).map(([k, v]) => [k, typeof v === 'string' && v.length > 60 ? v.slice(0, 40) + '…' : v])) : b;
const cookieOf = r => (r.setCookie.find(c => c.startsWith('refresh_token=')) || '').split(';')[0];
(async () => {
  const stamp = Date.now().toString().slice(-6);
  const user = { userName: 'olena' + stamp, email: `olena${stamp}@cinema.local`, password: 'Passw0rd!', fullName: 'Олена Тестова' };
  log(`# Лаб. 09 — Частина 1: Auth Service (через Gateway http://localhost:5000)\nКористувач: ${user.userName}`);

  let r = await http('POST', '/auth/register', { body: user });
  step('POST /auth/register', r, short(r.body));
  r = await http('POST', '/auth/register', { body: { ...user, userName: user.userName + 'x', password: 'weak' } });
  step('POST /auth/register — слабкий пароль (правила Identity)', r, r.body.errors || r.body);

  r = await http('POST', '/auth/login', { body: { login: user.userName, password: user.password } });
  step('POST /auth/login ДО підтвердження email (вхід заблоковано)', r, short(r.body));

  let mails = (await http('GET', `/auth/dev/emails?to=${user.email}`)).body;
  let verify = mails.find(m => m.data.type === 'verify-email');
  log('\nЛист підтвердження (mock email service):', { subject: verify.subject, to: verify.to, body: verify.body.slice(0, 120) + '…' });
  r = await http('POST', '/auth/resend-verification', { body: { email: user.email } });
  step('POST /auth/resend-verification', r, r.body);
  mails = (await http('GET', `/auth/dev/emails?to=${user.email}`)).body;
  verify = mails.find(m => m.data.type === 'verify-email');
  r = await http('POST', '/auth/verify-email', { body: { userId: verify.data.userId, token: verify.data.token } });
  step('POST /auth/verify-email', r, r.body);
  r = await http('POST', '/auth/verify-email', { body: { userId: verify.data.userId, token: 'invalid' } });
  step('POST /auth/verify-email — недійсний токен', r, short(r.body));

  r = await http('POST', '/auth/login', { body: { login: user.userName, password: user.password } });
  const login = r; let access = r.body.accessToken; let cookie = cookieOf(r);
  step('POST /auth/login', r, { ...short(r.body), setCookie: r.setCookie.map(c => c.replace(/=[^;]+/, '=…')) });
  const jwt = decode(access);
  log('\nДекодований access token (Auth Service):', jwt);
  log(`Час життя: ${(jwt.payload.exp - jwt.payload.nbf) / 60} хв`);

  r = await http('GET', `/users/${login.body.user.id}`, { token: access });
  step('GET /users/{id} — власний профіль', r, short(r.body));
  r = await http('GET', '/users', { token: access });
  step('GET /users — роль User (лише Admin)', r);
  r = await http('GET', '/users');
  step('GET /users без токена', r);
  r = await http('GET', '/api/bookings?page=1&pageSize=3', { token: access });
  step('GET /api/bookings з токеном Auth Service (Gateway → booking-api, власні замовлення)', r, r.body.totalCount !== undefined ? { totalCount: r.body.totalCount } : short(r.body));
  r = await http('GET', '/api/bookings?page=1&pageSize=3');
  step('GET /api/bookings без токена (Gateway)', r);
  r = await http('DELETE', '/api/bookings/1', { token: access });
  step('DELETE /api/bookings/1 роль User (orders:delete лише Admin)', r);

  // refresh rotation
  const oldCookie = cookie;
  r = await http('POST', '/auth/refresh-token', { cookie });
  cookie = cookieOf(r); access = r.body.accessToken;
  step('POST /auth/refresh-token (cookie) — ротація: нова пара токенів', r, { accessToken: short({ a: r.body.accessToken }).a, newCookie: cookie !== oldCookie });
  r = await http('POST', '/auth/refresh-token', { cookie: oldCookie });
  step('POST /auth/refresh-token СТАРИМ токеном — reuse detection (відкликаються всі)', r, short(r.body));
  r = await http('POST', '/auth/refresh-token', { cookie });
  step('POST /auth/refresh-token новим токеном після reuse — теж відкликаний', r, short(r.body));
  r = await http('GET', `/users/${login.body.user.id}/refresh-tokens`, { token: access });
  step('GET /users/{id}/refresh-tokens — історія сесій', r, Array.isArray(r.body) ? r.body.map(t => ({ isActive: t.isActive, replaced: t.replaced, revokedReason: t.revokedReason })) : r.body);

  // logout / revoke
  r = await http('POST', '/auth/login', { body: { login: user.email, password: user.password } });
  cookie = cookieOf(r); access = r.body.accessToken;
  r = await http('POST', '/auth/revoke-token', { token: access, cookie });
  step('POST /auth/revoke-token', r, r.body);
  r = await http('POST', '/auth/refresh-token', { cookie });
  step('POST /auth/refresh-token після revoke', r, short(r.body));
  r = await http('POST', '/auth/login', { body: { login: user.email, password: user.password } });
  cookie = cookieOf(r); access = r.body.accessToken;
  r = await http('POST', '/auth/logout', { token: access, cookie });
  step('POST /auth/logout', r, { body: r.body, setCookie: r.setCookie });

  // change password
  r = await http('POST', '/auth/login', { body: { login: user.email, password: user.password } });
  access = r.body.accessToken;
  r = await http('POST', '/auth/change-password', { token: access, body: { currentPassword: 'wrong-pass1A', newPassword: 'Changed1!pass' } });
  step('POST /auth/change-password — невірний поточний пароль', r, short(r.body));
  r = await http('POST', '/auth/change-password', { token: access, body: { currentPassword: user.password, newPassword: 'Changed1!pass' } });
  step('POST /auth/change-password', r, r.body);

  // forgot / reset
  r = await http('POST', '/auth/forgot-password', { body: { email: user.email } });
  step('POST /auth/forgot-password', r, r.body);
  r = await http('POST', '/auth/login', { body: { login: user.email, password: 'Changed1!pass' } });
  const cookieBeforeReset = cookieOf(r);
  const reset = (await http('GET', `/auth/dev/emails?to=${user.email}`)).body.find(m => m.data.type === 'reset-password');
  r = await http('POST', '/auth/reset-password', { body: { email: user.email, token: reset.data.token, newPassword: 'Reset1!pass' } });
  step('POST /auth/reset-password', r, r.body);
  r = await http('POST', '/auth/reset-password', { body: { email: user.email, token: reset.data.token, newPassword: 'Again1!pass' } });
  step('POST /auth/reset-password — той самий токен удруге (одноразовий)', r, short(r.body));
  r = await http('POST', '/auth/refresh-token', { cookie: cookieBeforeReset });
  step('POST /auth/refresh-token сесії до скидання пароля (відкликано)', r, short(r.body));
  r = await http('POST', '/auth/login', { body: { login: user.email, password: 'Reset1!pass' } });
  step('POST /auth/login з новим паролем', r, { user: r.body.user && r.body.user.userName });

  // lockout
  for (let i = 1; i <= 5; i++) r = await http('POST', '/auth/login', { body: { login: user.email, password: 'Wrong1!pass' } });
  step('5 невдалих спроб входу → lockout', r, short(r.body));
  r = await http('POST', '/auth/login', { body: { login: user.email, password: 'Reset1!pass' } });
  step('POST /auth/login правильним паролем під час lockout', r, short(r.body));

  // admin
  const adminPassword = secret('auth-admin-password');
  r = await http('POST', '/auth/login', { body: { login: 'admin', password: adminPassword } });
  const admin = r.body.accessToken;
  step('POST /auth/login — admin (сідінг ролей User/Admin)', r, { roles: r.body.user && r.body.user.roles });
  log('\nДекодований access token адміністратора (Auth Service):', decode(admin).payload);
  r = await http('GET', '/users?page=1&pageSize=5', { token: admin });
  step('GET /users — Admin', r, { totalCount: r.body.totalCount });
  r = await http('POST', `/users/${login.body.user.id}/roles`, { token: admin, body: { role: 'Admin' } });
  step('POST /users/{id}/roles — Admin призначає роль', r, short(r.body));
  r = await http('DELETE', `/users/${login.body.user.id}/roles/Admin`, { token: admin });
  step('DELETE /users/{id}/roles/Admin', r, short(r.body));
  r = await http('GET', '/api/bookings?page=1&pageSize=3', { token: admin });
  step('GET /api/bookings — Admin бачить усі замовлення', r, { totalCount: r.body.totalCount });
  r = await http('GET', '/api/payments', { token: admin });
  step('GET /api/payments — Admin (Gateway → payments-api)', r);
  r = await http('GET', '/api/aggregator/movies/1/full', { token: admin });
  step('GET /api/aggregator/movies/1/full — Gateway → Aggregator (Client Credentials до сервісів)', r, typeof r.body === 'object' ? Object.keys(r.body) : r.body);
  save('demo-auth.md');
})();
