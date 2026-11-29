// Лаб. 10: спільні помічники демонстраційних скриптів (kubectl, port-forward, HTTP)
const { execSync, spawn } = require('child_process');
const fs = require('fs');
const sleep = ms => new Promise(r => setTimeout(r, ms));
const out = [];
const log = (...a) => { const s = a.map(x => typeof x === 'string' ? x : JSON.stringify(x, null, 2)).join(' '); console.log(s); out.push(s); };
const save = file => fs.writeFileSync(file, out.join('\n') + '\n', 'utf8');
const kubectl = (args, { quiet } = {}) => {
  let r; try { r = execSync('kubectl ' + args, { encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'] }); } catch (e) { r = (e.stdout || '') + (e.stderr || ''); }
  if (!quiet) log('\n$ kubectl ' + args + '\n' + r.trimEnd());
  return r;
};
async function portForward(target, local, remote) {
  const pf = spawn('kubectl', ['port-forward', target, `${local}:${remote}`], { stdio: ['ignore', 'pipe', 'pipe'] });
  pf.stdout.on('data', d => process.stdout.write('[port-forward] ' + d));
  for (let i = 0; i < 30; i++) { await sleep(500); try { await fetch(`http://localhost:${local}/health/live`); return pf; } catch {} }
  return pf;
}
async function http(method, url, { token, body } = {}) {
  const headers = {};
  if (token) headers.Authorization = 'Bearer ' + token;
  if (body) headers['Content-Type'] = 'application/json';
  try {
    const r = await fetch(url, { method, headers, body: body ? JSON.stringify(body) : undefined, signal: AbortSignal.timeout(30000) });
    const t = await r.text(); let j; try { j = JSON.parse(t); } catch { j = t; }
    return { status: r.status, body: j };
  } catch (e) { return { status: 'ERR', body: e.message }; }
}
const short = body => {
  if (body && Array.isArray(body.items)) return { totalCount: body.totalCount, items: body.items.slice(0, 3).map(m => ({ id: m.id, title: m.title, releaseYear: m.releaseYear })) };
  const s = typeof body === 'string' ? body : JSON.stringify(body);
  return s.length > 400 ? s.slice(0, 400) + '…' : body;
};
module.exports = { sleep, log, save, kubectl, portForward, http, short };
