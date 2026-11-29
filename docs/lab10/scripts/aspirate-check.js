// Лаб. 10, Частина 1: перевірка платформи, розгорнутої aspirate apply
const fs = require('fs');
const path = require('path');
const { sleep, log, save, kubectl, portForward, http, short } = require('./k8s-common');
const OUT = process.argv[2] || '.';
const ADMIN_SECRETS = process.argv[3];   // aspirate-output/auth-api/.auth-api.extra.secrets (пароль admin, не в git)
(async () => {
  log('# Лаб. 10 — Частина 1: платформа в Kubernetes після aspirate apply');
  kubectl('config current-context');
  kubectl('get nodes');
  kubectl('get pods,services -o wide');
  kubectl('get deployments,statefulsets,configmaps,secrets,pvc');

  log('\n## Логи (останні 300 рядків кожного сервісу): попередження й помилки');
  for (const d of ['identityserver', 'auth-api', 'booking-api', 'catalog-api', 'reviews-api', 'payments-api', 'aggregator', 'gateway']) {
    const logs = kubectl(`logs deploy/${d} --tail=300`, { quiet: true });
    const bad = logs.split('\n').filter(l => /\b(fail|crit|error)\b|Exception|\[ERR\]|\[FTL\]/i.test(l));
    const started = logs.split('\n').filter(l => /Now listening|Application started|Started/.test(l)).length;
    log(`- ${d}: рядків з помилками ${bad.length}; повідомлень про старт ${started}` + (bad.length ? '\n    ' + bad.slice(0, 3).map(l => l.slice(0, 220)).join('\n    ') : ''));
  }

  log('\n## Gateway через port-forward');
  const svc = JSON.parse(kubectl('get service gateway -o json', { quiet: true }));
  const port = svc.spec.ports[0].port;
  log(`$ kubectl port-forward service/gateway 8080:${port}`);
  const pf = await portForward('service/gateway', 8080, port);
  const G = 'http://localhost:8080';
  let r = await http('GET', G + '/api/products');
  log(`\nGET ${G}/api/products без токена → ${r.status}`);
  const adminPassword = fs.readFileSync(ADMIN_SECRETS, 'utf8').split(/\r?\n/).find(l => l.startsWith('Identity__AdminPassword=')).split('=')[1];
  r = await http('POST', G + '/auth/login', { body: { login: 'admin', password: adminPassword } });
  log(`POST ${G}/auth/login (admin, Auth Service у кластері) → ${r.status}`);
  const token = r.body.accessToken;
  r = await http('GET', G + '/api/products?page=1&pageSize=3', { token });
  log(`GET ${G}/api/products?page=1&pageSize=3 → ${r.status}`, short(r.body));
  for (const u of ['/api/bookings?page=1&pageSize=2', '/api/reviews?page=1&pageSize=2', '/api/aggregator/movies/1/full', '/api/payments']) {
    r = await http('GET', G + u, { token });
    log(`GET ${G}${u} → ${r.status}`, typeof r.body === 'object' && !Array.isArray(r.body) ? Object.keys(r.body).slice(0, 8) : short(r.body));
  }
  await sleep(1000);
  const gw = kubectl('logs deploy/gateway --tail=200', { quiet: true }).split('\n').filter(l => /catalog/i.test(l)).slice(-4);
  log('\n$ kubectl logs deploy/gateway | findstr catalog\n' + gw.map(l => l.slice(0, 260)).join('\n'));
  pf.kill();
  kubectl('get pods');
  save(path.join(OUT, 'aspirate-apply.md'));
})();
