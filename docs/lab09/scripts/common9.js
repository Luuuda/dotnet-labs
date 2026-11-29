const { execSync } = require('child_process');
const fs = require('fs');
const G = 'http://localhost:5000';
const sleep = ms => new Promise(r => setTimeout(r, ms));
const sh = c => { try { return execSync(c, { encoding: 'utf8' }); } catch (e) { return 'ERR ' + e.message + (e.stdout || ''); } };
const secrets = () => sh('dotnet user-secrets list --project ' + require('path').resolve(__dirname, '../../../Platform.AppHost'));
const secret = name => (new RegExp('Parameters:' + name + ' = (\\S+)').exec(secrets()) || [])[1];
async function http(method, url, { body, token, cookie, form, headers = {} } = {}) {
  const h = { ...headers };
  if (body !== undefined) h['Content-Type'] = 'application/json';
  if (form) h['Content-Type'] = 'application/x-www-form-urlencoded';
  if (token) h.Authorization = 'Bearer ' + token;
  if (cookie) h.Cookie = cookie;
  try {
    const r = await fetch(url.startsWith('http') ? url : G + url, { method, headers: h, redirect: 'manual',
      body: form ? new URLSearchParams(form).toString() : body !== undefined ? JSON.stringify(body) : undefined, signal: AbortSignal.timeout(30000) });
    const t = await r.text(); let j; try { j = JSON.parse(t); } catch { j = t; }
    return { status: r.status, body: j, headers: r.headers, setCookie: r.headers.getSetCookie ? r.headers.getSetCookie() : [] };
  } catch (e) { return { status: 'ERR', body: e.message, headers: new Headers(), setCookie: [] }; }
}
const decode = jwt => { const [h, p] = jwt.split('.').slice(0, 2).map(x => JSON.parse(Buffer.from(x, 'base64url').toString())); return { header: h, payload: p }; };
let out = [];
const log = (...a) => { const s = a.map(x => typeof x === 'string' ? x : JSON.stringify(x, null, 2)).join(' '); console.log(s); out.push(s); };
const step = (title, r, extra) => log(`\n### ${title}\n→ HTTP ${r.status}` + (extra ? `\n${typeof extra === 'string' ? extra : JSON.stringify(extra, null, 2)}` : ''));
const save = file => fs.writeFileSync(file, out.join('\n') + '\n', 'utf8');
module.exports = { G, sleep, sh, secret, http, decode, log, step, save };
