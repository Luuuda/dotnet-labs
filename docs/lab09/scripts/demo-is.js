// Лаб. 09, Частина 2: Duende IdentityServer — Authorization Code (postman), PKCE (swagger), Client Credentials (aggregator_service)
const crypto = require('crypto');
const { secret, http, decode, log, step, save } = require('./common9');
const IS = 'http://localhost:5010';
const short = s => typeof s === 'string' && s.length > 60 ? s.slice(0, 40) + '…' : s;

// Мінімальний «браузер»: cookie jar + ручні редиректи
function browser() {
  const jar = new Map();
  const cookie = () => [...jar].map(([k, v]) => `${k}=${v}`).join('; ');
  const store = r => r.setCookie.forEach(c => { const [kv] = c.split(';'); const i = kv.indexOf('='); jar.set(kv.slice(0, i), kv.slice(i + 1)); });
  return {
    async get(url) { const r = await http('GET', url, { cookie: cookie() }); store(r); return r; },
    async post(url, form) { const r = await http('POST', url, { cookie: cookie(), form }); store(r); return r; },
  };
}
async function authorizationCode({ clientId, user, password, scope, pkce, redirectUri }) {
  const b = browser();
  const verifier = crypto.randomBytes(32).toString('base64url');
  const challenge = crypto.createHash('sha256').update(verifier).digest('base64url');
  const q = new URLSearchParams({ client_id: clientId, response_type: 'code', scope, redirect_uri: redirectUri, state: 'lab09', nonce: 'n1' });
  if (pkce) { q.set('code_challenge', challenge); q.set('code_challenge_method', 'S256'); }
  let r = await b.get(`${IS}/connect/authorize?${q}`);
  if (r.status < 300 || r.status > 399) return { error: r.status, body: typeof r.body === 'string' ? r.body.slice(0, 300) : r.body };
  let loc = new URL(r.headers.get('location'), IS).toString();
  if (!loc.includes('/Account/Login')) return { error: 'redirect', location: loc };
  r = await b.get(loc);
  const html = r.body;
  const token = /name="__RequestVerificationToken" type="hidden" value="([^"]+)"/.exec(html)[1];
  const returnUrl = /name="Input.ReturnUrl" value="([^"]+)"/.exec(html)[1].replace(/&amp;/g, '&');
  r = await b.post(loc.split('?')[0] + '?ReturnUrl=' + encodeURIComponent(returnUrl), {
    'Input.Username': user, 'Input.Password': password, 'Input.ReturnUrl': returnUrl, 'Input.Button': 'login', __RequestVerificationToken: token });
  for (let i = 0; i < 5 && r.status >= 300 && r.status < 400; i++) {
    loc = new URL(r.headers.get('location'), IS).toString();
    if (loc.startsWith(redirectUri)) break;
    r = await b.get(loc);
  }
  const code = new URL(loc).searchParams.get('code');
  return { code, verifier };
}

(async () => {
  log('# Лаб. 09 — Частина 2: Duende IdentityServer (http://localhost:5010)');
  const disco = (await http('GET', `${IS}/.well-known/openid-configuration`)).body;
  log('\n### Discovery document', { issuer: disco.issuer, token_endpoint: disco.token_endpoint, scopes_supported: disco.scopes_supported,
    grant_types_supported: disco.grant_types_supported, code_challenge_methods_supported: disco.code_challenge_methods_supported });

  // ---- Client Credentials (aggregator_service) ----
  const aggSecret = secret('aggregator-client-secret');
  let r = await http('POST', `${IS}/connect/token`, { form: { grant_type: 'client_credentials', client_id: 'aggregator_service', client_secret: aggSecret, scope: 'orders_api products_api' } });
  step('POST /connect/token — Client Credentials (aggregator_service)', r, { token_type: r.body.token_type, expires_in: r.body.expires_in, scope: r.body.scope });
  const cc = r.body.access_token;
  log('\nДекодований Client Credentials token (немає sub — токен сервісу, не користувача):', decode(cc));
  r = await http('POST', `${IS}/connect/token`, { form: { grant_type: 'client_credentials', client_id: 'aggregator_service', client_secret: 'wrong', scope: 'orders_api' } });
  step('POST /connect/token — неправильний client_secret', r, r.body);
  r = await http('POST', `${IS}/connect/token`, { form: { grant_type: 'client_credentials', client_id: 'aggregator_service', client_secret: aggSecret, scope: 'payments_api' } });
  step('POST /connect/token — scope, не дозволений клієнту (payments_api)', r, r.body);
  r = await http('GET', 'http://localhost:5180/api/bookings?page=1&pageSize=2', { token: cc });
  step('GET booking-api /api/bookings з CC-токеном (scope orders_api → orders.read)', r, { totalCount: r.body.totalCount });
  r = await http('POST', 'http://localhost:5180/api/bookings', { token: cc, body: {} });
  step('POST booking-api /api/bookings з CC-токеном (немає orders.write)', r);
  r = await http('GET', 'http://localhost:5480/api/payments', { token: cc });
  step('GET payments-api з CC-токеном (audience не payments_api)', r);
  r = await http('GET', '/api/aggregator/movies/1/full', { token: cc });
  step('GET Gateway → Aggregator /movies/1/full (Aggregator сам бере CC-токен для gRPC)', r, typeof r.body === 'object' ? Object.keys(r.body) : short(r.body));

  // ---- Authorization Code (postman, confidential) ----
  const pmRedirect = 'https://oauth.pstmn.io/v1/callback';
  for (const [user, role] of [['alice', 'admin'], ['bob', 'user']]) {
    const { code, verifier, error, body, location } = await authorizationCode({ clientId: 'postman', user, password: 'Pass123$',
      scope: 'openid profile email roles orders.read orders.write products.read offline_access', redirectUri: pmRedirect, pkce: true });
    if (!code) { log('\nПомилка authorize', { error, body, location }); continue; }
    log(`\n### Authorization Code (postman): ${user} увійшов через UI IdentityServer → code=${code.slice(0, 12)}…`);
    r = await http('POST', `${IS}/connect/token`, { form: { grant_type: 'authorization_code', client_id: 'postman', client_secret: 'secret', code, redirect_uri: pmRedirect, code_verifier: verifier } });
    step(`POST /connect/token (authorization_code, ${user})`, r, { token_type: r.body.token_type, expires_in: r.body.expires_in, scope: r.body.scope, refresh_token: !!r.body.refresh_token, id_token: !!r.body.id_token });
    const at = r.body.access_token;
    log(`\nДекодований access token IdentityServer (${user}, роль ${role}):`, decode(at).payload);
    r = await http('GET', `${IS}/connect/userinfo`, { token: at });
    step('GET /connect/userinfo', r, r.body);
    r = await http('GET', 'http://localhost:5180/api/bookings?page=1&pageSize=2', { token: at });
    step(`GET booking-api /api/bookings (${user})`, r, { totalCount: r.body.totalCount });
    r = await http('DELETE', 'http://localhost:5180/api/bookings/999999', { token: at });
    step(`DELETE booking-api /api/bookings/999999 (${user}, scope orders.write)`, r);
    r = await http('GET', 'http://localhost:5480/api/payments', { token: at });
    step(`GET payments-api /api/payments (${user}: у токені немає audience payments_api)`, r);
  }

  // ---- swagger: public client + PKCE ----
  const swRedirect = 'http://localhost:5180/swagger/oauth2-redirect.html';
  const noPkce = await authorizationCode({ clientId: 'swagger', user: 'alice', password: 'Pass123$', scope: 'openid profile orders_api', redirectUri: swRedirect, pkce: false });
  log('\n### swagger без PKCE (RequirePkce = true) → IdentityServer відмовляє', noPkce.code ? { unexpectedCode: true } : { error: noPkce.error, location: noPkce.location && noPkce.location.slice(0, 120) });
  const sw = await authorizationCode({ clientId: 'swagger', user: 'alice', password: 'Pass123$', scope: 'openid profile orders_api', redirectUri: swRedirect, pkce: true });
  r = await http('POST', `${IS}/connect/token`, { form: { grant_type: 'authorization_code', client_id: 'swagger', code: sw.code, redirect_uri: swRedirect, code_verifier: 'wrong-verifier-wrong-verifier-wrong-verifier-123' } });
  step('POST /connect/token swagger — неправильний code_verifier', r, r.body);
  const sw2 = await authorizationCode({ clientId: 'swagger', user: 'alice', password: 'Pass123$', scope: 'openid profile orders_api', redirectUri: swRedirect, pkce: true });
  r = await http('POST', `${IS}/connect/token`, { form: { grant_type: 'authorization_code', client_id: 'swagger', code: sw2.code, redirect_uri: swRedirect, code_verifier: sw2.verifier } });
  step('POST /connect/token swagger + PKCE (без client_secret)', r, { scope: r.body.scope, expires_in: r.body.expires_in });
  save('demo-is.md');
})();
