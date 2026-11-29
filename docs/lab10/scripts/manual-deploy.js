// Лаб. 10, Частини 2–3: ручне розгортання gateway + catalog-api (deploy/k8s) і контрольні точки
const { execSync } = require('child_process');
const crypto = require('crypto');
const path = require('path');
const { sleep, log, save, kubectl, portForward, http, short } = require('./k8s-common');
const REPO = process.argv[2];                    // корінь репозиторію
const OUT = process.argv[3] || '.';
const K8S = path.join(REPO, 'deploy', 'k8s');
const sh = (c, cwd = REPO) => { log('\n$ ' + c); const r = execSync(c, { cwd, encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'], timeout: 1200000 }); log(r.trimEnd().split('\n').slice(-6).join('\n')); return r; };
const mask = v => v.slice(0, 4) + '…(' + v.length + ' симв.)';

// HS256 JWT «як від Auth Service» (Лаб. 09): той самий ключ, що в Secret gateway-secrets і catalog-secrets
function jwt(key, role = 'Admin') {
  const b64 = o => Buffer.from(JSON.stringify(o)).toString('base64url');
  const now = Math.floor(Date.now() / 1000);
  const head = b64({ alg: 'HS256', typ: 'JWT' });
  const body = b64({ sub: 'k8s-demo', unique_name: 'k8s-demo', role, iss: 'cinema-auth-service', aud: 'cinema-platform', nbf: now, iat: now, exp: now + 900 });
  const sig = crypto.createHmac('sha256', key).update(head + '.' + body).digest('base64url');
  return `${head}.${body}.${sig}`;
}
const waitReady = async (label, want, seconds = 240) => {
  for (let i = 0; i < seconds / 5; i++) {
    const pods = JSON.parse(kubectl(`get pods -l ${label} -o json`, { quiet: true })).items;
    const ready = pods.filter(p => (p.status.containerStatuses || []).every(c => c.ready) && p.status.phase === 'Running' && !p.metadata.deletionTimestamp).length;
    if (ready >= want) return true;
    await sleep(5000);
  }
  return false;
};

(async () => {
  log('# Лаб. 10 — Частини 2–3: ручне розгортання (deploy/k8s)');

  // ---- образи з власних Dockerfile
  sh('docker build -t catalog-api:v1 -f Services/Catalog/CatalogService.Api/Dockerfile .');
  sh('docker build -t gateway:v1 -f Platform.ApiGateway/Dockerfile .');
  log(execSync('docker images --format "{{.Repository}}:{{.Tag}}  {{.Size}}" catalog-api:v1', { encoding: 'utf8' }) + execSync('docker images --format "{{.Repository}}:{{.Tag}}  {{.Size}}" gateway:v1', { encoding: 'utf8' }));

  // ---- Secrets: kubectl create secret (значення — зі змінних, у YAML / git їх немає)
  const saPassword = 'Cat' + crypto.randomBytes(9).toString('base64url') + '9!';
  const jwtKey = (/Parameters:jwt-secret = (\S+)/.exec(execSync(`dotnet user-secrets list --project "${path.join(REPO, 'Platform.AppHost')}"`, { encoding: 'utf8' })) || [])[1]
    || crypto.randomBytes(48).toString('base64url');
  const catalogDb = `Server=catalog-sql,1433;Database=CinemaCatalogEf;User Id=sa;Password=${saPassword};TrustServerCertificate=True;Connect Timeout=15`;
  log(`\nSA_PASSWORD = ${mask(saPassword)}, JWT_KEY = ${mask(jwtKey)} (ключ Лаб. 09 з user secrets AppHost)`);
  for (const s of ['catalog-sql-secrets', 'catalog-secrets', 'gateway-secrets']) kubectl(`delete secret ${s} --ignore-not-found`, { quiet: true });
  execSync(`kubectl create secret generic catalog-sql-secrets --from-literal=MSSQL_SA_PASSWORD="${saPassword}"`);
  execSync(`kubectl create secret generic catalog-secrets --from-literal=ConnectionStrings__CatalogDb="${catalogDb}" --from-literal=Jwt__SecretKey="${jwtKey}"`);
  execSync(`kubectl create secret generic gateway-secrets --from-literal=Jwt__SecretKey="${jwtKey}"`);
  log('$ kubectl create secret generic catalog-sql-secrets --from-literal=MSSQL_SA_PASSWORD="$SA_PASSWORD"');
  log('$ kubectl create secret generic catalog-secrets --from-literal=ConnectionStrings__CatalogDb="$CATALOG_DB" --from-literal=Jwt__SecretKey="$JWT_KEY"');
  log('$ kubectl create secret generic gateway-secrets --from-literal=Jwt__SecretKey="$JWT_KEY"');
  kubectl('get secrets');

  // ---- маніфести
  kubectl(`apply -f "${path.join(K8S, 'configmap.yaml')}"`);
  kubectl(`apply -f "${path.join(K8S, 'catalog-sql.yaml')}"`);
  kubectl(`apply -f "${path.join(K8S, 'catalog-api-deployment.yaml')}" -f "${path.join(K8S, 'catalog-api-service.yaml')}"`);
  kubectl(`apply -f "${path.join(K8S, 'gateway-deployment.yaml')}" -f "${path.join(K8S, 'gateway-service.yaml')}"`);
  log('\nОчікування Ready: catalog-sql 1, catalog-api 2, gateway 2 …');
  log('catalog-sql ready: ' + await waitReady('app=catalog-sql', 1));
  log('catalog-api ready: ' + await waitReady('app=catalog-api', 2, 300));
  log('gateway ready: ' + await waitReady('app=gateway', 2));
  kubectl('get pods,services -o wide');
  kubectl('get endpoints catalog-api gateway');
  const describe = kubectl('describe pod -l app=catalog-api', { quiet: true });
  log('\n$ kubectl describe pod -l app=catalog-api   (фрагмент: проби, envFrom, події)\n' +
    describe.split('\n').filter(l => /^Name:|Image:|Liveness|Readiness|Startup|Environment Variables from|ConfigMap|Secret|Ready|Events|Scheduled|Pulled|Created|Started|Unhealthy/.test(l)).slice(0, 40).join('\n'));

  // ---- Gateway -> catalog-api через DNS Kubernetes
  log('\n## Запит через port-forward: Gateway -> catalog-api');
  log('$ kubectl port-forward service/gateway 8080:80');
  let pf = await portForward('service/gateway', 8080, 80);
  const G = 'http://localhost:8080';
  const token = jwt(jwtKey);
  let r = await http('GET', G + '/api/products');
  log(`GET ${G}/api/products без токена → ${r.status}`);
  r = await http('GET', G + '/api/products?page=1&pageSize=5', { token });
  log(`GET ${G}/api/products?page=1&pageSize=5 (Bearer, роль Admin) → ${r.status}`, short(r.body));
  r = await http('GET', G + '/api/movies/1', { token });
  log(`GET ${G}/api/movies/1 → ${r.status}`, r.body && r.body.title ? { id: r.body.id, title: r.body.title, genres: r.body.genres } : short(r.body));
  await sleep(1500);
  const gw = kubectl('logs -l app=gateway --tail=100 --prefix', { quiet: true }).split('\n').filter(l => /catalog/i.test(l)).slice(-3);
  log('\n$ kubectl logs deploy/gateway | findstr catalog');
  for (const l of gw) { try { const j = JSON.parse(l.slice(l.indexOf('{'))); log(`${l.slice(0, l.indexOf('{')).trim()} ${j.Method} ${j.Path} -> route ${j.Route} / cluster ${j.Cluster} (${j.Destination}): ${j.StatusCode} за ${j.ElapsedMs} мс`); } catch { log(l.slice(0, 250)); } }
  const cat = kubectl('exec deploy/gateway -- printenv services__catalog-api__http__0', { quiet: true }).trim();
  log(`\n$ kubectl exec deploy/gateway -- printenv services__catalog-api__http__0\n${cat}`);

  // ---- 1) видалення пода: Deployment одразу створює новий
  log('\n## Контрольна точка: видалення пода');
  const before = JSON.parse(kubectl('get pods -l app=catalog-api -o json', { quiet: true })).items.map(p => p.metadata.name);
  kubectl(`delete pod ${before[0]} --wait=false`);
  await sleep(2000);
  kubectl('get pods -l app=catalog-api');
  log('catalog-api знову 2/2 Ready: ' + await waitReady('app=catalog-api', 2, 300));
  kubectl('get pods -l app=catalog-api');
  kubectl('get rs -l app=catalog-api');

  // ---- 2) readiness: база недоступна
  log('\n## Контрольна точка: readiness при недоступній базі');
  const restarts = () => JSON.parse(kubectl('get pods -l app=catalog-api -o json', { quiet: true })).items.map(p => `${p.metadata.name}: ready=${p.status.containerStatuses[0].ready} restarts=${p.status.containerStatuses[0].restartCount}`).join('\n');
  log('До зупинки бази:\n' + restarts());
  kubectl('scale deploy/catalog-sql --replicas=0');
  for (let i = 0; i < 18; i++) { await sleep(5000); const ps = JSON.parse(kubectl('get pods -l app=catalog-api -o json', { quiet: true })).items; if (ps.every(p => !p.status.containerStatuses[0].ready)) break; }
  kubectl('get pods -l app=catalog-api');
  log('Після зупинки бази:\n' + restarts());
  kubectl('get endpoints catalog-api');
  r = await http('GET', G + '/api/products?page=1&pageSize=2', { token });
  log(`GET ${G}/api/products під час недоступної бази → ${r.status} (Gateway не має Ready-подів catalog-api)`);
  const ev = kubectl('describe pod -l app=catalog-api', { quiet: true }).split('\n').filter(l => /Readiness probe failed|Liveness probe failed/.test(l)).slice(-3);
  log('\n$ kubectl describe pod -l app=catalog-api | findstr probe\n' + ev.map(l => l.trim().slice(0, 260)).join('\n'));
  await sleep(25000);
  log('Ще через 25 с (liveness не перезапускає поди — RESTARTS не змінюється):\n' + restarts());
  kubectl('scale deploy/catalog-sql --replicas=1');
  log('catalog-sql ready: ' + await waitReady('app=catalog-sql', 1));
  log('catalog-api знову Ready: ' + await waitReady('app=catalog-api', 2, 300));
  log('Після повернення бази:\n' + restarts());
  kubectl('get endpoints catalog-api');
  pf.kill(); pf = await portForward('service/gateway', 8080, 80);
  r = await http('GET', G + '/api/products?page=1&pageSize=2', { token });
  log(`GET ${G}/api/products після повернення бази → ${r.status}`, short(r.body));

  // ---- 3) ConfigMap: нове значення видно лише після rollout restart
  log('\n## Контрольна точка: зміна ConfigMap');
  kubectl(`patch configmap gateway-config --type merge -p "{\\"data\\":{\\"DEMO_SETTING\\":\\"lab10-changed\\"}}"`);
  const beforeRestart = kubectl('exec deploy/gateway -- printenv DEMO_SETTING', { quiet: true }).trim();
  log('$ kubectl exec deploy/gateway -- printenv DEMO_SETTING   (до перезапуску)\n' + (/lab10-changed/.test(beforeRestart) ? beforeRestart : `(змінної немає: «${beforeRestart}» — envFrom читається лише під час старту контейнера)`));
  kubectl('rollout restart deploy/gateway');
  kubectl('rollout status deploy/gateway --timeout=180s');
  log('$ kubectl exec deploy/gateway -- printenv DEMO_SETTING   (після rollout restart)\n' + kubectl('exec deploy/gateway -- printenv DEMO_SETTING', { quiet: true }).trim());
  kubectl(`patch configmap gateway-config --type json -p "[{\\"op\\":\\"remove\\",\\"path\\":\\"/data/DEMO_SETTING\\"}]"`);

  // ---- 4) Secret лише в Base64
  log('\n## Контрольна точка: Secret — Base64, а не шифрування');
  const enc = kubectl('get secret gateway-secrets -o jsonpath="{.data.Jwt__SecretKey}"', { quiet: true }).trim();
  const dec = Buffer.from(enc, 'base64').toString();
  log('$ kubectl get secret gateway-secrets -o yaml\n' + kubectl('get secret gateway-secrets -o yaml', { quiet: true }).replace(enc, enc.slice(0, 12) + '…(base64)').split('\n').filter(l => !/uid|resourceVersion|creationTimestamp|managedFields/.test(l)).join('\n'));
  log(`base64 -d → ${mask(dec)}; збігається з ключем, переданим у kubectl create secret: ${dec === jwtKey}`);

  pf.kill();
  kubectl('get pods,services');
  save(path.join(OUT, 'manual-deploy.md'));
})().catch(e => { log('ERROR ' + e.stack); save(path.join(OUT, 'manual-deploy.md')); });
