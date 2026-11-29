// Лаб. 10: наочна демонстрація для знімка — відновлення пода і readiness при недоступній базі
const { execSync } = require('child_process');
const sleep = ms => new Promise(r => setTimeout(r, ms));
const k = (args, label) => { console.log('\n> kubectl ' + args + (label ? '   # ' + label : '')); try { process.stdout.write(execSync('kubectl ' + args, { encoding: 'utf8' })); } catch (e) { process.stdout.write((e.stdout || '') + (e.stderr || '')); } };
const pods = () => JSON.parse(execSync('kubectl get pods -l app=catalog-api -o json', { encoding: 'utf8' })).items;
(async () => {
  k('get pods -l app=catalog-api', 'дві репліки');
  k(`delete pod ${pods()[0].metadata.name} --wait=false`);
  await sleep(1500);
  k('get pods -l app=catalog-api', 'Deployment одразу створив новий под');
  for (let i = 0; i < 60 && pods().filter(p => p.status.containerStatuses?.[0]?.ready).length < 2; i++) await sleep(3000);
  k('scale deploy/catalog-sql --replicas=0', 'зупиняємо базу');
  for (let i = 0; i < 30 && pods().some(p => p.status.containerStatuses?.[0]?.ready); i++) await sleep(3000);
  await sleep(20000);
  k('get pods -l app=catalog-api', 'Running, але 0/1 READY; RESTARTS = 0 (liveness ок)');
  k('get endpoints catalog-api', 'трафік на поди не йде');
  k('scale deploy/catalog-sql --replicas=1', 'повертаємо базу');
  for (let i = 0; i < 80 && pods().filter(p => p.status.containerStatuses?.[0]?.ready).length < 2; i++) await sleep(3000);
  k('get pods -l app=catalog-api', 'знову 1/1 READY без перезапусків');
  k('get endpoints catalog-api');
})();
