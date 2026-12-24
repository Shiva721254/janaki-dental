// Zero-dependency Node 25 CDP runner for P00 Synthetic Offline Proof (OFF-01..OFF-10)
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';

const PORT = 5199;
const BASE_URL = `http://127.0.0.1:${PORT}`;
const SERVER_DIR = path.resolve('proofs/p00-offline-proof/Server');

const BROWSERS = [
  { name: 'Chrome', exe: 'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe' },
  { name: 'Edge', exe: 'C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe' }
].filter(b => fs.existsSync(b.exe));

const sleep = ms => new Promise(r => setTimeout(r, ms));

async function waitForHttp(url, timeoutMs = 15000) {
  const start = Date.now();
  while (Date.now() - start < timeoutMs) {
    try {
      const r = await fetch(url);
      if (r.ok) return;
    } catch {}
    await sleep(200);
  }
  throw new Error(`Timeout waiting for ${url}`);
}

function buildBrowserLaunchArgs(exe, debugPort, userDataDir) {
  return [
    `--remote-debugging-port=${debugPort}`, `--user-data-dir=${userDataDir}`,
    exe.includes('msedge') ? '--headless' : '--headless=new',
    '--no-sandbox', '--disable-gpu', '--no-first-run', '--no-default-browser-check',
    '--edge-skip-compat-layer-relaunch',
    '--disable-features=NetworkServiceSandbox,RendererCodeIntegrity,msEdgeFRE,msEdgeOnRamp',
    'about:blank'
  ];
}

function handleCdpSocketMessage(pending, rawData) {
  const msg = JSON.parse(rawData);
  if (!msg.id || !pending.has(msg.id)) return;
  const { res, rej } = pending.get(msg.id);
  pending.delete(msg.id);
  if (msg.error) rej(new Error(msg.error.message));
  else res(msg.result);
}

async function openCdpWebSocket(wsUrl, pending) {
  const ws = new WebSocket(wsUrl);
  await new Promise((res, rej) => {
    ws.addEventListener('open', res, { once: true });
    ws.addEventListener('error', rej, { once: true });
  });
  ws.addEventListener('message', ev => handleCdpSocketMessage(pending, ev.data.toString()));
  return ws;
}

class CdpBrowser {
  constructor(exe, userDataDir, debugPort) {
    this.exe = exe;
    this.userDataDir = userDataDir;
    this.debugPort = debugPort;
    this.proc = null;
    this.ws = null;
    this.nextId = 1;
    this.pending = new Map();
  }

  async spawnAndDiscoverTarget() {
    const args = buildBrowserLaunchArgs(this.exe, this.debugPort, this.userDataDir);
    this.proc = spawn(this.exe, args, { stdio: ['ignore', 'ignore', 'pipe'] });
    this.stderr = '';
    this.proc.stderr.on('data', d => { this.stderr += d.toString(); });
    await waitForHttp(`http://127.0.0.1:${this.debugPort}/json/list`, 15000);
    const pages = await (await fetch(`http://127.0.0.1:${this.debugPort}/json/list`)).json();
    const target = pages.find(p => p.type === 'page' && p.webSocketDebuggerUrl);
    if (!target) throw new Error('No page target found: ' + JSON.stringify(pages));
    return target;
  }

  async launch(url) {
    const target = await this.spawnAndDiscoverTarget();
    this.ws = await openCdpWebSocket(target.webSocketDebuggerUrl, this.pending);
    await this.send('Runtime.enable');
    await this.send('Network.enable');
    await this.send('Page.enable');
    await this.send('Page.navigate', { url });
    await this.waitForAppReady();
  }

  registerPendingCall(id, method, res, rej) {
    const timer = setTimeout(() => {
      if (this.pending.delete(id)) rej(new Error(`CDP timeout on ${method}`));
    }, 15000);
    this.pending.set(id, {
      res: v => { clearTimeout(timer); res(v); },
      rej: e => { clearTimeout(timer); rej(e); }
    });
  }

  send(method, params = {}) {
    const id = this.nextId++;
    return new Promise((res, rej) => {
      this.registerPendingCall(id, method, res, rej);
      this.ws.send(JSON.stringify({ id, method, params }));
    });
  }

  async eval(expr) {
    const r = await this.send('Runtime.evaluate', { expression: expr, awaitPromise: true, returnByValue: true });
    if (r.exceptionDetails) throw new Error(JSON.stringify(r.exceptionDetails));
    return r.result?.value;
  }

  async waitForAppReady() {
    for (let i = 0; i < 60; i++) {
      try { if (await this.eval('Boolean(window.P00App)')) return; } catch {}
      await sleep(150);
    }
    const diag = await this.eval('JSON.stringify({ href: location.href, readyState: document.readyState, title: document.title })').catch(e => String(e));
    throw new Error(`P00App did not initialize (diag=${diag})`);
  }

  async setOffline(offline, latencyMs = 0, throughputBps = -1) {
    await this.send('Network.emulateNetworkConditions', {
      offline, latency: latencyMs, downloadThroughput: throughputBps, uploadThroughput: throughputBps
    });
  }

  async reload() {
    await this.send('Page.reload', { ignoreCache: false });
    await sleep(600);
    await this.waitForAppReady();
  }

  async close() {
    try { this.ws?.close(); } catch {}
    if (this.proc && !this.proc.killed) {
      this.proc.kill('SIGKILL');
      await sleep(500);
    }
  }
}

function scanFileForPlaintext(rootDir, fullPath, needles, hits) {
  try {
    if (fs.statSync(fullPath).size > 15 * 1024 * 1024) return;
    const buf = fs.readFileSync(fullPath);
    for (const n of needles) {
      if (buf.includes(Buffer.from(n))) hits.push({ file: path.relative(rootDir, fullPath), needle: n });
    }
  } catch {}
}

function walkPlaintextDir(rootDir, currentDir, needles, hits) {
  let entries;
  try { entries = fs.readdirSync(currentDir, { withFileTypes: true }); } catch { return; }
  for (const e of entries) {
    const full = path.join(currentDir, e.name);
    if (e.isDirectory()) walkPlaintextDir(rootDir, full, needles, hits);
    else scanFileForPlaintext(rootDir, full, needles, hits);
  }
}

function scanDirForPlaintext(dir, needles) {
  const hits = [];
  walkPlaintextDir(dir, dir, needles, hits);
  return hits;
}

function queueAppointment(pc, apptId, opId, details) {
  const payload = JSON.stringify({ operationId: opId, ...details, expectedVersion: 0 });
  return pc.eval(`P00App.queueOutbox('reception', '/api/v1/appointments/${apptId}', ${payload}, '${opId}')`);
}

function browserPutJson(pc, url, payloadObj) {
  const body = JSON.stringify(payloadObj);
  return pc.eval(`fetch('${url}', { method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(${body}) }).then(async r => ({ status: r.status, body: await r.json().catch(() => null) }))`);
}

async function runOff01(pcA, browser, profileA) {
  await pcA.eval(`P00App.loginAndSync('dentist1', 'Den1-Synthetic-Pass!')`);
  await pcA.eval(`P00App.lockScreen()`);
  await pcA.eval(`P00App.loginAndSync('reception1', 'Rec1-Synthetic-Pass!')`);
  const recClinical = await pcA.eval(`P00App.readPartition('clinical')`);
  const rawIdb = await pcA.eval(`P00App.inspectRawIndexedDbText()`);
  const rawLeaks = ['Test Patient 001', 'CONFIDENTIAL-CLINICAL-NOTE-SYNTHETIC-001'].filter(s => rawIdb.includes(s));
  const diskLeaks = scanDirForPlaintext(profileA, ['CONFIDENTIAL-CLINICAL-NOTE-SYNTHETIC-001', 'Test Patient 001']);
  const pass = !recClinical.ok && rawLeaks.length === 0 && diskLeaks.length === 0;
  return { id: 'OFF-01', browser: browser.name, pass, actual: `reception clinical read=${recClinical.reason}; rawIDB leaks=${rawLeaks.length}; profile disk leaks=${diskLeaks.length}` };
}

async function runOff02(pcA, browser) {
  const persist = await pcA.eval(`P00App.checkPersistence()`);
  return {
    id: 'OFF-02', browser: browser.name, pass: typeof persist.requested === 'boolean' && persist.quotaBytes > 0,
    status: persist.requested ? 'PASS' : 'PARTIAL',
    actual: `persistDenied=${!persist.requested} (already=${persist.already}, requested=${persist.requested}), usage=${persist.usageBytes}B, quota=${Math.round(persist.quotaBytes / 1e6)}MB (installed-PWA clinic check still required)`
  };
}

async function runOff03(pcA, browser, dayHandoff) {
  await pcA.eval(`P00App.loginAndSync('reception2', 'Rec2-Synthetic-Pass!')`);
  await pcA.eval(`P00App.lockScreen()`);
  await pcA.eval(`P00App.unlockOffline('reception1', 'Rec1-Synthetic-Pass!')`);
  await pcA.setOffline(true);
  const apptId = crypto.randomUUID();
  const opId = crypto.randomUUID();
  await queueAppointment(pcA, apptId, opId, { patientId: '00000000-0000-0000-0000-000000000001', patientName: 'Test Patient 001', chairNumber: 2, dentistName: 'Dr. Synthetic B', startUtc: `${dayHandoff}T05:00:00Z`, endUtc: `${dayHandoff}T05:30:00Z`, treatmentSummary: 'Check-up', offlineAuthor: 'reception1' });
  return finishOff03(pcA, browser, apptId);
}

async function finishOff03(pcA, browser, apptId) {
  const lockRes = await pcA.eval(`P00App.lockScreen()`);
  await pcA.setOffline(false);
  await pcA.eval(`P00App.loginAndSync('reception2', 'Rec2-Synthetic-Pass!')`);
  const flush = await pcA.eval(`P00App.flushOutbox()`);
  const stats = await (await fetch(`${BASE_URL}/api/v1/proof/stats`)).json();
  const audit = stats.auditEntries.find(a => a.resourceId === apptId);
  const pass = lockRes.unlockedParts.length === 0 && flush[0]?.state === 'accepted' && audit?.offlineAuthor === 'reception1' && audit?.transmittingUser === 'reception2';
  return { id: 'OFF-03', browser: browser.name, pass, status: 'PASS', actual: `jsKeyRefsCleared=${lockRes.unlockedParts.length === 0}, colleague sync=${flush[0]?.state}, audit author=${audit?.offlineAuthor} -> sender=${audit?.transmittingUser}` };
}

async function testLostDeviceBlock(pcA) {
  const activeDevId = await pcA.eval(`P00App.getDeviceId()`);
  const lostDevId = 'dev-lost-' + crypto.randomUUID().slice(0, 8);
  await pcA.eval(`P00App.setDeviceId('${lostDevId}')`);
  await fetch(`${BASE_URL}/api/v1/admin/block-device/${lostDevId}`, { method: 'POST' });
  const blocked = await pcA.eval(`P00App.recoverWithServerKey('reception1', 'Another-Pass!', 'reception')`);
  await pcA.eval(`P00App.setDeviceId('${activeDevId}')`);
  return blocked;
}

async function runOff04(pcA, browser) {
  await pcA.eval(`P00App.lockScreen()`);
  const wrongPass = await pcA.eval(`P00App.unlockOffline('reception1', 'WRONG-PASS')`);
  await pcA.eval(`P00App.loginAndSync('reception1', 'Rec1-Synthetic-Pass!')`);
  const recovered = await pcA.eval(`P00App.recoverWithServerKey('reception1', 'New-Synthetic-Pass!', 'reception')`);
  const unlockNew = await pcA.eval(`P00App.unlockOffline('reception1', 'New-Synthetic-Pass!')`);
  await pcA.eval(`P00App.recoverWithServerKey('reception1', 'Rec1-Synthetic-Pass!', 'reception')`);
  const blocked = await testLostDeviceBlock(pcA);
  const pass = !wrongPass.ok && recovered.ok && unlockNew.ok && !blocked.ok && blocked.status === 403;
  return { id: 'OFF-04', browser: browser.name, pass, actual: `wrongPass=${wrongPass.reason}, recoveryOk=${recovered.ok}, unlockNewPass=${unlockNew.ok}, blockedDeviceStatus=${blocked.status}` };
}

async function runOff05(pcA, browser, dayRestart) {
  await pcA.eval(`P00App.loginAndSync('reception1', 'Rec1-Synthetic-Pass!')`);
  await pcA.setOffline(true);
  const opId = crypto.randomUUID();
  await queueAppointment(pcA, crypto.randomUUID(), opId, { patientId: '00000000-0000-0000-0000-000000000002', patientName: 'Test Patient 002', chairNumber: 3, dentistName: 'Dr. Synthetic A', startUtc: `${dayRestart}T06:00:00Z`, endUtc: `${dayRestart}T06:30:00Z`, treatmentSummary: 'Filling', offlineAuthor: 'reception1' });
  await pcA.close();
  await pcA.launch(BASE_URL);
  return verifyOff05AfterRelaunch(pcA, browser, opId);
}

async function verifyOff05AfterRelaunch(pcA, browser, opId) {
  const unlocked = await pcA.eval(`P00App.unlockOffline('reception1', 'Rec1-Synthetic-Pass!')`);
  const outbox = await pcA.eval(`P00App.getOutboxSummary()`);
  const foundPending = outbox.some(o => o.operationId === opId && o.state === 'pending');
  await pcA.eval(`P00App.loginAndSync('reception1', 'Rec1-Synthetic-Pass!')`);
  const flush = await pcA.eval(`P00App.flushOutbox()`);
  const pass = unlocked.ok && foundPending && flush.some(f => f.operationId === opId && f.state === 'accepted');
  return { id: 'OFF-05', browser: browser.name, pass, status: 'PARTIAL', actual: `browserKillSurvived=${foundPending}, syncedAfterRelaunch=${flush.find(f => f.operationId === opId)?.state} (OS reboot not tested)` };
}

async function runOff06(pcA, browser) {
  await pcA.setOffline(false, 180, 200000);
  const v18Sync = await pcA.eval(`P00App.loginAndSync('dentist1', 'Den1-Synthetic-Pass!')`);
  await pcA.setOffline(true);
  const readRec = await pcA.eval(`P00App.readPartition('reception')`);
  const readClin = await pcA.eval(`P00App.readPartition('clinical')`);
  await pcA.eval(`P00App.lockScreen()`);
  await pcA.eval(`P00App.setLastServerContactUtc('${new Date(Date.now() - 8 * 86400 * 1000).toISOString()}')`);
  const expired = await pcA.eval(`P00App.unlockOffline('dentist1', 'Den1-Synthetic-Pass!')`);
  await pcA.setOffline(false, 0, -1);
  return formatOff06Result(browser, v18Sync, readRec, readClin, expired);
}

function formatOff06Result(browser, v18Sync, readRec, readClin, expired) {
  const pass = v18Sync.ok && readRec.readMs <= 2000 && readRec.data.patients.length === 200
    && readRec.data.appointments.length >= 210 && readClin.data.notes.length >= 40
    && !expired.ok && expired.reason === 'offline_7_day_lock';
  return { id: 'OFF-06', browser: browser.name, pass, status: 'PARTIAL', actual: `simulatedV18Sync=${v18Sync.syncMs}ms, offlineRead=${readRec.readMs}ms (200 patients, ${readRec.data.appointments.length} appts, ${readClin.data.notes.length} notes), 7-day lock=${expired.reason}` };
}

async function syncOfflineClinicalNote(pcA) {
  await pcA.eval(`P00App.loginAndSync('dentist1', 'Den1-Synthetic-Pass!')`);
  await pcA.setOffline(true);
  const noteOpId = crypto.randomUUID();
  const payload = JSON.stringify({ operationId: noteOpId, patientId: '00000000-0000-0000-0000-000000000001', allergiesStatus: 'Penicillin', diagnosis: 'Tooth 36 pulpitis', noteText: 'Synthetic offline visit note', offlineAuthor: 'dentist1' });
  await pcA.eval(`P00App.queueOutbox('clinical', '/api/v1/clinical/notes/${crypto.randomUUID()}', ${payload}, '${noteOpId}')`);
  await pcA.setOffline(false);
  const flush = await pcA.eval(`P00App.flushOutbox()`);
  return flush.find(f => f.operationId === noteOpId);
}

async function runOff07(pcA, browser) {
  const noteRec = await syncOfflineClinicalNote(pcA);
  await pcA.eval(`P00App.loginAndSync('reception1', 'Rec1-Synthetic-Pass!')`);
  await pcA.setOffline(true);
  const payOpId = crypto.randomUUID();
  const payload = JSON.stringify({ operationId: payOpId, billId: crypto.randomUUID(), patientId: '00000000-0000-0000-0000-000000000001', amountNpr: 3000.00, method: 'QR', qrReference: 'QR-SYN-001', offlineAuthor: 'reception1' });
  await pcA.eval(`P00App.queueOutbox('reception', '/api/v1/billing/payments/${crypto.randomUUID()}', ${payload}, '${payOpId}')`);
  await pcA.setOffline(false);
  const payRes = (await pcA.eval(`P00App.flushOutbox()`)).find(f => f.operationId === payOpId);
  const pass = noteRec?.state === 'accepted' && payRes?.state === 'accepted' && payRes?.receipt?.remainingBalanceNpr === 6000 && Boolean(payRes?.receipt?.serverBillNumber?.startsWith('JDC-2026-'));
  return { id: 'OFF-07', browser: browser.name, pass, actual: `note=${noteRec?.state}, bill=${payRes?.receipt?.serverBillNumber}, balance=NPR ${payRes?.receipt?.remainingBalanceNpr}` };
}

async function runOff08(pcA, browser) {
  const retryOpId = crypto.randomUUID();
  const payload = JSON.stringify({ operationId: retryOpId, billId: crypto.randomUUID(), patientId: '00000000-0000-0000-0000-000000000003', amountNpr: 3000.00, method: 'Cash', qrReference: null, offlineAuthor: 'reception1' });
  await pcA.eval(`P00App.queueOutbox('reception', '/api/v1/billing/payments/${crypto.randomUUID()}', ${payload}, '${retryOpId}')`);
  const drop = (await pcA.eval(`P00App.flushOutbox({ faultDropResponse: true })`)).find(d => d.operationId === retryOpId);
  const retry = (await pcA.eval(`P00App.flushOutbox({ faultDropResponse: false })`)).find(f => f.operationId === retryOpId);
  const pass = drop?.state === 'pending_retry' && retry?.state === 'accepted' && retry?.receipt?.idempotentReplay === true && retry?.receipt?.remainingBalanceNpr === 6000;
  return { id: 'OFF-08', browser: browser.name, pass, actual: `1st(drop)=${drop?.state}, 2nd(retry)=${retry?.state}, idempotentReplay=${retry?.receipt?.idempotentReplay}, balance=NPR ${retry?.receipt?.remainingBalanceNpr}` };
}

async function runOff09(pcA, pcB, browser) {
  await pcB.launch(BASE_URL);
  await pcB.eval(`P00App.loginAndSync('reception2', 'Rec2-Synthetic-Pass!')`);
  await pcA.setOffline(true);
  await pcB.setOffline(true);
  const start = `2026-12-31T08:${browser.name === 'Chrome' ? '00' : '30'}:00Z`;
  const end = `2026-12-31T08:${browser.name === 'Chrome' ? '30' : '59'}:00Z`;
  const clashA = crypto.randomUUID();
  const opA = crypto.randomUUID();
  const opB = crypto.randomUUID();
  return executeOff09Conflict(pcA, pcB, browser, { clashA, opA, opB, start, end });
}

async function executeOff09Conflict(pcA, pcB, browser, c) {
  await queueAppointment(pcA, c.clashA, c.opA, { patientId: '00000000-0000-0000-0000-000000000004', patientName: 'Test Patient 004', chairNumber: 1, dentistName: 'Dr. Synthetic A', startUtc: c.start, endUtc: c.end, treatmentSummary: 'Cleaning', offlineAuthor: 'reception1' });
  await queueAppointment(pcB, crypto.randomUUID(), c.opB, { patientId: '00000000-0000-0000-0000-000000000005', patientName: 'Test Patient 005', chairNumber: 1, dentistName: 'Dr. Synthetic A', startUtc: c.start, endUtc: c.end, treatmentSummary: 'Filling', offlineAuthor: 'reception2' });
  await pcA.setOffline(false);
  const resA = (await pcA.eval(`P00App.flushOutbox()`)).find(f => f.operationId === c.opA);
  await pcB.setOffline(false);
  const resB = (await pcB.eval(`P00App.flushOutbox()`)).find(f => f.operationId === c.opB);
  const pass = resA?.state === 'accepted' && resB?.status === 409 && resB?.state === 'conflict' && resB?.receipt?.conflictWith?.appointmentId === c.clashA;
  return { id: 'OFF-09', browser: browser.name, pass, status: 'PARTIAL', actual: `inMemoryConflict: PC-A=${resA?.state}, PC-B=${resB?.state} (HTTP ${resB?.status}, conflictWith=${resB?.receipt?.conflictWith?.patientName})` };
}

async function queueUpgradeBatch(pcA, upgMonth) {
  const ops = [];
  for (let i = 0; i < 3; i++) {
    const op = crypto.randomUUID();
    ops.push(op);
    await queueAppointment(pcA, crypto.randomUUID(), op, { patientId: `00000000-0000-0000-0000-00000000001${i}`, patientName: `Test Patient 01${i}`, chairNumber: i + 1, dentistName: 'Dr. Synthetic A', startUtc: `2027-${upgMonth}-0${i + 1}T05:00:00Z`, endUtc: `2027-${upgMonth}-0${i + 1}T05:30:00Z`, treatmentSummary: 'Upgrade test', offlineAuthor: 'reception1' });
  }
  return ops;
}

function formatUpgradeResults(browser, swBefore, migration, swAct, allOk) {
  const swPass = swBefore.includes('p00-proof-cache-v1') && swAct.ok && swAct.caches.includes('p00-proof-cache-v2') && !swAct.caches.includes('p00-proof-cache-v1');
  return [
    { id: 'OFF-10', browser: browser.name, pass: migration.dbVersion === 2 && migration.preservedOutboxCount >= 3 && allOk, status: 'PASS', actual: `schema v${migration.dbVersion}, preserved=${migration.preservedOutboxCount}, 3/3 v1 queued ops accepted=${allOk}` },
    { id: 'NEG-06', browser: browser.name, pass: swPass, status: 'PASS', actual: `swBefore=[${swBefore.join(',')}], swAfter=[${swAct.caches.join(',')}], activated=${swAct.ok}` }
  ];
}

async function runOff10AndNeg06(pcA, browser, upgMonth) {
  const swBefore = await pcA.eval(`caches.keys()`);
  await pcA.setOffline(true);
  const upgOps = await queueUpgradeBatch(pcA, upgMonth);
  await fetch(`${BASE_URL}/api/v1/admin/sw-version/2`, { method: 'POST' });
  const migration = await pcA.eval(`P00App.upgradeSchemaToV2()`);
  await pcA.setOffline(false);
  const swAct = await pcA.eval(`P00App.activateSwUpdate()`);
  const flush = await pcA.eval(`P00App.flushOutbox({ clientVersion: '1.0' })`);
  const allOk = upgOps.every(op => flush.some(f => f.operationId === op && f.state === 'accepted'));
  return formatUpgradeResults(browser, swBefore, migration, swAct, allOk);
}

async function runNeg01a(pcA, browser) {
  await pcA.eval(`P00App.loginAndSync('dentist1', 'Den1-Synthetic-Pass!')`);
  await pcA.eval(`P00App.loginAndSync('reception1', 'Rec1-Synthetic-Pass!')`);
  const local = await pcA.eval(`P00App.readPartition('clinical')`);
  const apiRes = await browserPutJson(pcA, `/api/v1/clinical/notes/${crypto.randomUUID()}`, { operationId: crypto.randomUUID(), patientId: '00000000-0000-0000-0000-000000000001', allergiesStatus: 'None', diagnosis: 'Unauthorized', noteText: 'Should fail', offlineAuthor: 'reception1' });
  return { id: 'NEG-01a', browser: browser.name, pass: !local.ok && apiRes.status === 403, status: 'PASS', actual: `direct dentist->reception online switch: localClinical=${local.reason}, clinicalApiStatus=${apiRes.status}` };
}

async function runNeg01b(pcA, browser) {
  await pcA.eval(`P00App.loginAndSync('dentist1', 'Den1-Synthetic-Pass!')`);
  const failed = await pcA.eval(`P00App.loginAndSync('reception1', 'WRONG-ONLINE-PASS')`);
  const clin = await pcA.eval(`P00App.readPartition('clinical')`);
  const noteRes = await browserPutJson(pcA, `/api/v1/clinical/notes/${crypto.randomUUID()}`, { operationId: crypto.randomUUID(), patientId: '00000000-0000-0000-0000-000000000001', allergiesStatus: 'None', diagnosis: 'Stale cookie', noteText: 'Must be 401', offlineAuthor: 'dentist1' });
  const copyStatus = await pcA.eval(`fetch('/api/v1/offline-copy').then(r => r.status)`);
  const pass = !failed.ok && failed.status === 401 && !clin.ok && noteRes.status === 401 && copyStatus === 401;
  return { id: 'NEG-01b', browser: browser.name, pass, status: 'PASS', actual: `failed online switch from dentist: loginStatus=${failed.status}, localClinical=${clin.reason}, clinicalApi=${noteRes.status}, offlineCopyApi=${copyStatus}` };
}

async function runNeg01c(pcA, browser) {
  await pcA.eval(`P00App.loginAndSync('dentist1', 'Den1-Synthetic-Pass!')`);
  await pcA.setOffline(true);
  const sw = await pcA.eval(`P00App.unlockOffline('reception1', 'Rec1-Synthetic-Pass!')`);
  const clin = await pcA.eval(`P00App.readPartition('clinical')`);
  const rec = await pcA.eval(`P00App.readPartition('reception')`);
  return { id: 'NEG-01c', browser: browser.name, pass: sw.ok && !clin.ok && rec.ok, status: 'PASS', actual: `direct offline dentist->reception switch: opened=[${sw.openedParts?.join(',')}], localClinical=${clin.reason}, localReceptionOk=${rec.ok}` };
}

async function runNeg01d(pcA, browser) {
  await pcA.eval(`P00App.unlockOffline('dentist1', 'Den1-Synthetic-Pass!')`);
  const failed = await pcA.eval(`P00App.unlockOffline('reception1', 'WRONG-OFFLINE-PASS')`);
  const clin = await pcA.eval(`P00App.readPartition('clinical')`);
  const rec = await pcA.eval(`P00App.readPartition('reception')`);
  await pcA.setOffline(false);
  await pcA.eval(`P00App.loginAndSync('reception1', 'Rec1-Synthetic-Pass!')`);
  return { id: 'NEG-01d', browser: browser.name, pass: !failed.ok && !clin.ok && !rec.ok, status: 'PASS', actual: `failed offline unlock: reason=${failed.reason}, localClinical=${clin.reason}, localReception=${rec.reason}` };
}

async function runNeg02(pcA, browser) {
  const raw = await pcA.eval(`P00App.inspectRawIndexedDbText()`);
  const leaks = ['JDC-2026-', 'Test Patient 004', 'remainingBalanceNpr', 'conflictWith'].filter(s => raw.includes(s));
  const hasEnc = raw.includes('"encryptedReceipt"');
  return { id: 'NEG-02', browser: browser.name, pass: leaks.length === 0 && hasEnc, status: 'PASS', actual: `plaintextReceiptLeaks=${leaks.length}, encryptedReceiptPresent=${hasEnc}` };
}

async function runNeg04(pcA, browser) {
  const devId = await pcA.eval(`P00App.getDeviceId()`);
  const getSt = await pcA.eval(`fetch('/api/v1/recovery-key/${devId}/clinical').then(r => r.status)`);
  const postSt = await pcA.eval(`fetch('/api/v1/recovery-key', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ deviceId: '${devId}', part: 'clinical', wrappedKeyBase64: 'ZmFrZQ==' }) }).then(r => r.status)`);
  await pcA.eval(`fetch('/api/v1/auth/logout', { method: 'POST' })`);
  const unauth = await pcA.eval(`fetch('/api/v1/recovery-key/${devId}/reception').then(r => r.status)`);
  return { id: 'NEG-04', browser: browser.name, pass: unauth === 401 && getSt === 403 && postSt === 403, status: 'PASS', actual: `unauthGet=${unauth}, receptionGetClinical=${getSt}, receptionPostClinical=${postSt}` };
}

async function runNeg05(pcA, browser) {
  await pcA.eval(`P00App.loginAndSync('reception1', 'Rec1-Synthetic-Pass!')`);
  const payUrl = `/api/v1/billing/payments/${crypto.randomUUID()}`;
  const base = { operationId: crypto.randomUUID(), billId: crypto.randomUUID(), patientId: '00000000-0000-0000-0000-000000000006', method: 'Cash', qrReference: null, offlineAuthor: 'reception1' };
  const r1 = await browserPutJson(pcA, payUrl, { ...base, amountNpr: 3000.00 });
  const r2 = await browserPutJson(pcA, payUrl, { ...base, amountNpr: 5000.00 });
  const pass = r1.status === 200 && r2.status === 409 && r2.body?.state === 'operation_id_payload_mismatch';
  return { id: 'NEG-05', browser: browser.name, pass, status: 'PASS', actual: `1st=${r1.status} (${r1.body?.state}), tamperedReplay=${r2.status} (${r2.body?.state})` };
}

async function runNeg03(pcA, browser) {
  await pcA.setOffline(true);
  const evict = await pcA.eval(`P00App.simulateStorageEviction()`);
  await pcA.setOffline(false);
  const resync = await pcA.eval(`P00App.loginAndSync('reception1', 'Rec1-Synthetic-Pass!')`);
  return { id: 'NEG-03', browser: browser.name, pass: evict.evicted === true && Boolean(evict.warning) && resync.ok, status: 'PASS', actual: `evictedDetected=${evict.evicted}, warning="${evict.warning}", resyncOk=${resync.ok}` };
}

async function runCoreOfflineScenarios(pcA, pcB, browser, profileA) {
  const m = browser.name === 'Chrome' ? '03' : '04';
  const upgM = browser.name === 'Chrome' ? '01' : '02';
  const out = [await runOff01(pcA, browser, profileA), await runOff02(pcA, browser)];
  out.push(await runOff03(pcA, browser, `2027-${m}-01`), await runOff04(pcA, browser));
  out.push(await runOff05(pcA, browser, `2027-${m}-02`), await runOff06(pcA, browser));
  out.push(await runOff07(pcA, browser), await runOff08(pcA, browser), await runOff09(pcA, pcB, browser));
  out.push(...await runOff10AndNeg06(pcA, browser, upgM));
  return out;
}

async function runNegativeScenarios(pcA, browser) {
  return [
    await runNeg01a(pcA, browser), await runNeg01b(pcA, browser),
    await runNeg01c(pcA, browser), await runNeg01d(pcA, browser),
    await runNeg02(pcA, browser), await runNeg04(pcA, browser),
    await runNeg05(pcA, browser), await runNeg03(pcA, browser)
  ];
}

async function cleanupSuite(pcA, pcB, profileA, profileB) {
  await pcA.close();
  await pcB.close();
  try { fs.rmSync(profileA, { recursive: true, force: true }); } catch {}
  try { fs.rmSync(profileB, { recursive: true, force: true }); } catch {}
}

function createSuiteBrowsers(browser, baseDebugPort) {
  const profileRoot = path.resolve('proofs/p00-offline-proof/.profiles');
  fs.mkdirSync(profileRoot, { recursive: true });
  const profileA = fs.mkdtempSync(path.join(profileRoot, `${browser.name}-A-`));
  const profileB = fs.mkdtempSync(path.join(profileRoot, `${browser.name}-B-`));
  return { profileA, profileB, pcA: new CdpBrowser(browser.exe, profileA, baseDebugPort), pcB: new CdpBrowser(browser.exe, profileB, baseDebugPort + 1) };
}

async function runSuiteForBrowser(browser, baseDebugPort) {
  const { profileA, profileB, pcA, pcB } = createSuiteBrowsers(browser, baseDebugPort);
  try {
    await pcA.launch(BASE_URL);
    await pcA.eval('P00App.registerSw()');
    return [...await runCoreOfflineScenarios(pcA, pcB, browser, profileA), ...await runNegativeScenarios(pcA, browser)];
  } finally {
    await cleanupSuite(pcA, pcB, profileA, profileB);
  }
}

async function executeBrowserRun(b, port) {
  await fetch(`${BASE_URL}/api/v1/admin/sw-version/1`, { method: 'POST' });
  try {
    const res = await runSuiteForBrowser(b, port);
    for (const r of res) console.log(`[${!r.pass ? 'FAIL' : (r.status ?? 'PASS')}] ${r.id} (${r.browser}): ${r.actual}`);
    return res;
  } catch (err) {
    console.error(`[ERROR] ${b.name} suite failed:`, err.message);
    return [{ id: 'SUITE', browser: b.name, pass: false, actual: err.message }];
  }
}

function summarizeAndWriteResults(allResults) {
  const pass = allResults.filter(r => r.pass && (r.status ?? 'PASS') === 'PASS').length;
  const partial = allResults.filter(r => r.pass && r.status === 'PARTIAL').length;
  const fail = allResults.filter(r => !r.pass).length;
  const summary = { total: allResults.length, pass, partial, fail };
  const outPath = path.resolve('proofs/p00-offline-proof/proof-results.json');
  fs.writeFileSync(outPath, JSON.stringify({ runUtc: new Date().toISOString(), summary, results: allResults }, null, 2));
  console.log(`\nSummary: ${summary.pass} PASS, ${summary.partial} PARTIAL, ${summary.fail} FAIL (${summary.total} executed).`);
  process.exitCode = fail > 0 ? 1 : 0;
}

async function runAllBrowsers() {
  const allResults = [];
  let port = 9222;
  for (const b of BROWSERS) {
    allResults.push(...await executeBrowserRun(b, port));
    port += 10;
  }
  summarizeAndWriteResults(allResults);
}

function startProofServer() {
  console.log('Starting .NET 10 P00 proof server...');
  const server = spawn('dotnet', ['bin/Debug/net10.0/P00ProofServer.dll', '--urls', BASE_URL], { cwd: SERVER_DIR, stdio: ['ignore', 'pipe', 'pipe'] });
  const state = { server, stderr: '' };
  server.stderr.on('data', d => { state.stderr += d.toString(); });
  return state;
}

async function main() {
  const srv = startProofServer();
  try {
    await waitForHttp(`${BASE_URL}/api/v1/proof/stats`, 25000);
    console.log(`Server ready at ${BASE_URL}. Browsers: ${BROWSERS.map(b => b.name).join(', ')}`);
    await runAllBrowsers();
  } catch (err) {
    console.error('Proof run failed:', err, srv.stderr);
    process.exitCode = 1;
  } finally { srv.server.kill('SIGKILL'); }
}

main();
