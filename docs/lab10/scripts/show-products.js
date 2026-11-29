// Лаб. 10: наочна перевірка для знімка екрана — port-forward до Gateway і запит /api/products
const crypto = require('crypto');
const { execSync } = require('child_process');
const { portForward, http, sleep } = require('./k8s-common');
(async () => {
  const key = Buffer.from(execSync('kubectl get secret gateway-secrets -o jsonpath="{.data.Jwt__SecretKey}"', { encoding: 'utf8' }).replace(/"/g, '').trim(), 'base64').toString();
  const b64 = o => Buffer.from(JSON.stringify(o)).toString('base64url');
  const now = Math.floor(Date.now() / 1000);
  const h = b64({ alg: 'HS256', typ: 'JWT' }), p = b64({ sub: 'k8s-demo', unique_name: 'k8s-demo', role: 'Admin', iss: 'cinema-auth-service', aud: 'cinema-platform', nbf: now, exp: now + 900 });
  const token = `${h}.${p}.${crypto.createHmac('sha256', key).update(h + '.' + p).digest('base64url')}`;
  console.log('> kubectl port-forward service/gateway 8080:80');
  const pf = await portForward('service/gateway', 8080, 80);
  await sleep(500);
  console.log('\n> curl http://localhost:8080/api/products');
  let r = await http('GET', 'http://localhost:8080/api/products');
  console.log(`HTTP ${r.status} (без токена: Gateway перевіряє JWT, Лаб. 09)`);
  console.log('\n> curl -H "Authorization: Bearer <JWT>" "http://localhost:8080/api/products?page=1&pageSize=4"');
  r = await http('GET', 'http://localhost:8080/api/products?page=1&pageSize=4', { token });
  console.log(`HTTP ${r.status}`);
  console.log(JSON.stringify({ totalCount: r.body.totalCount, items: r.body.items.map(m => ({ id: m.id, title: m.title, releaseYear: m.releaseYear, durationMinutes: m.durationMinutes, ageRating: m.ageRating })) }, null, 2));
  await sleep(1500);
  console.log('\n> kubectl logs deploy/gateway | findstr catalog');
  const logs = execSync('kubectl logs -l app=gateway --tail=50 --prefix', { encoding: 'utf8' }).split('\n').filter(l => /catalog/.test(l)).slice(-2);
  for (const l of logs) { const j = JSON.parse(l.slice(l.indexOf('{'))); console.log(`${l.slice(0, l.indexOf('{')).trim()} ${j.Method} ${j.Path} -> route ${j.Route} / cluster ${j.Cluster} (${j.Destination}): ${j.StatusCode}`); }
  pf.kill();
})();
