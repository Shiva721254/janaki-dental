// Zero-dependency Node 25 CDP runner for P00 Synthetic Offline Proof (OFF-01..OFF-10)
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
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

  async launch(url) {
    this.proc = spawn(this.exe, [
      `--remote-debugging-port=${this.debugPort}`,
      `--user-data-dir=${this.userDataDir}`,
      this.exe.includes('msedge') ? '--headless' : '--headless=new',
      '--no-sandbox',
      '--disable-gpu',
      '--no-first-run',
      '--no-default-browser-check',
      '--edge-skip-compat-layer-relaunch',
      '--disable-features=NetworkServiceSandbox,RendererCodeIntegrity,msEdgeFRE,msEdgeOnRamp',
      'about:blank'
    ], { stdio: ['ignore', 'ignore', 'pipe'] });
    this.stderr = '';
    this.proc.stderr.on('data', d => { this.stderr += d.toString(); });

    try {
      await waitForHttp(`http://127.0.0.1:${this.debugPort}/json/list`, 15000);
    } catch (e) {
      throw new Error(`${e.message}\nBrowser stderr: ${this.stderr.slice(0, 800)}`);
    }
    let pages = await (await fetch(`http://127.0.0.1:${this.debugPort}/json/list`)).json();
    let target = pages.find(p => p.type === 'page' && p.webSocketDebuggerUrl);
    if (!target) throw new Error('No page target found: ' + JSON.stringify(pages));

    this.ws = new WebSocket(target.webSocketDebuggerUrl);
    await new Promise((res, rej) => {
      this.ws.addEventListener('open', res, { once: true });
      this.ws.addEventListener('error', rej, { once: true });
    });
    this.ws.addEventListener('message', ev => {
      const msg = JSON.parse(ev.data.toString());
      if (msg.id && this.pending.has(msg.id)) {
        const { res, rej } = this.pending.get(msg.id);
        this.pending.delete(msg.id);
        if (msg.error) rej(new Error(msg.error.message));
        else res(msg.result);
      }
    });
    await this.send('Runtime.enable');
    await this.send('Network.enable');
    await this.send('Page.enable');
    const navRes = await this.send('Page.navigate', { url });
    try {
      await this.waitForAppReady();
    } catch (e) {
      throw new Error(`${e.message} (targetUrl=${target.url}, navRes=${JSON.stringify(navRes)}, stderr=${this.stderr.slice(0, 400)})`);
    }
  }

  send(method, params = {}) {
    const id = this.nextId++;
    return new Promise((res, rej) => {
      const timer = setTimeout(() => {
        if (this.pending.delete(id)) rej(new Error(`CDP timeout on ${method}`));
      }, 15000);
      this.pending.set(id, {
        res: v => { clearTimeout(timer); res(v); },
        rej: e => { clearTimeout(timer); rej(e); }
      });
      this.ws.send(JSON.stringify({ id, method, params }));
    });
  }

  async eval(expr) {
    const r = await this.send('Runtime.evaluate', {
      expression: expr,
      awaitPromise: true,
      returnByValue: true
    });
    if (r.exceptionDetails) throw new Error(JSON.stringify(r.exceptionDetails));
    return r.result?.value;
  }

  async waitForAppReady() {
    for (let i = 0; i < 60; i++) {
      try {
        const ready = await this.eval('Boolean(window.P00App)');
        if (ready) return;
      } catch {}
      await sleep(150);
    }
    const diag = await this.eval('JSON.stringify({ href: location.href, readyState: document.readyState, title: document.title })').catch(e => String(e));
    throw new Error(`P00App did not initialize (diag=${diag})`);
  }

  async setOffline(offline, latencyMs = 0, throughputBps = -1) {
    await this.send('Network.emulateNetworkConditions', {
      offline,
      latency: latencyMs,
      downloadThroughput: throughputBps,
      uploadThroughput: throughputBps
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

function scanDirForPlaintext(dir, needles) {
  const hits = [];
  const walk = (p) => {
    let entries;
    try { entries = fs.readdirSync(p, { withFileTypes: true }); } catch { return; }
    for (const e of entries) {
      const full = path.join(p, e.name);
      if (e.isDirectory()) walk(full);
      else {
        try {
          const stat = fs.statSync(full);
          if (stat.size > 15 * 1024 * 1024) continue;
          const buf = fs.readFileSync(full);
          for (const n of needles) {
            if (buf.includes(Buffer.from(n))) hits.push({ file: path.relative(dir, full), needle: n });
          }
        } catch {}
      }
    }
  };
  walk(dir);
  return hits;
}

async function runSuiteForBrowser(browser, baseDebugPort) {
  const results = [];
  const testMonth = browser.name === 'Chrome' ? '03' : '04';
  const dayHandoff = `2027-${testMonth}-01`;
  const dayRestart = `2027-${testMonth}-02`;
  const upgMonth = browser.name === 'Chrome' ? '01' : '02';
  const profileRoot = path.resolve('proofs/p00-offline-proof/.profiles');
  fs.mkdirSync(profileRoot, { recursive: true });
  const profileA = fs.mkdtempSync(path.join(profileRoot, `${browser.name}-A-`));
  const profileB = fs.mkdtempSync(path.join(profileRoot, `${browser.name}-B-`));
  const pcA = new CdpBrowser(browser.exe, profileA, baseDebugPort);
  const pcB = new CdpBrowser(browser.exe, profileB, baseDebugPort + 1);

  try {
    await pcA.launch(BASE_URL);
    await pcA.eval('P00App.registerSw()');

    // OFF-01: Role-partition separation & autofill hygiene
    await pcA.eval(`P00App.loginAndSync('dentist1', 'Den1-Synthetic-Pass!')`);
    await pcA.eval(`P00App.lockScreen()`);
    await pcA.eval(`P00App.loginAndSync('reception1', 'Rec1-Synthetic-Pass!')`);
    const recClinicalAttempt = await pcA.eval(`P00App.readPartition('clinical')`);
    const rawIdb = await pcA.eval(`P00App.inspectRawIndexedDbText()`);
    const rawLeaks = ['Test Patient 001', 'CONFIDENTIAL-CLINICAL-NOTE-SYNTHETIC-001'].filter(s => rawIdb.includes(s));
    const diskLeaks = scanDirForPlaintext(profileA, ['CONFIDENTIAL-CLINICAL-NOTE-SYNTHETIC-001', 'Test Patient 001']);
    results.push({
      id: 'OFF-01',
      browser: browser.name,
      pass: !recClinicalAttempt.ok && rawLeaks.length === 0 && diskLeaks.length === 0,
      actual: `reception clinical read=${recClinicalAttempt.reason}; rawIDB leaks=${rawLeaks.length}; profile disk leaks=${diskLeaks.length}${diskLeaks.length ? ' (' + diskLeaks.map(d => d.file).join(', ') + ')' : ''}`
    });

    // OFF-02: Persistent browser storage (honest check — headless non-installed PWA denies persist())
    const persist = await pcA.eval(`P00App.checkPersistence()`);
    results.push({
      id: 'OFF-02',
      browser: browser.name,
      pass: typeof persist.requested === 'boolean' && persist.quotaBytes > 0,
      status: persist.requested ? 'PASS' : 'PARTIAL',
      actual: `persistDenied=${!persist.requested} (already=${persist.already}, requested=${persist.requested}), usage=${persist.usageBytes}B, quota=${Math.round(persist.quotaBytes / 1e6)}MB (installed-PWA clinic check still required)`
    });

    // OFF-03: Shared-device handoff & lock
    await pcA.eval(`P00App.loginAndSync('reception2', 'Rec2-Synthetic-Pass!')`);
    await pcA.eval(`P00App.lockScreen()`);
    await pcA.eval(`P00App.unlockOffline('reception1', 'Rec1-Synthetic-Pass!')`);
    await pcA.setOffline(true);
    const handoffApptId = crypto.randomUUID();
    const handoffOpId = crypto.randomUUID();
    await pcA.eval(`P00App.queueOutbox('reception', '/api/v1/appointments/${handoffApptId}', {
      operationId: '${handoffOpId}', patientId: '00000000-0000-0000-0000-000000000001',
      patientName: 'Test Patient 001', chairNumber: 2, dentistName: 'Dr. Synthetic B',
      startUtc: '${dayHandoff}T05:00:00Z', endUtc: '${dayHandoff}T05:30:00Z',
      treatmentSummary: 'Check-up', offlineAuthor: 'reception1', expectedVersion: 0
    }, '${handoffOpId}')`);
    const lockRes = await pcA.eval(`P00App.lockScreen()`);
    await pcA.setOffline(false);
    await pcA.eval(`P00App.loginAndSync('reception2', 'Rec2-Synthetic-Pass!')`);
    const handoffFlush = await pcA.eval(`P00App.flushOutbox()`);
    const statsAfterHandoff = await (await fetch(`${BASE_URL}/api/v1/proof/stats`)).json();
    const handoffAudit = statsAfterHandoff.auditEntries.find(a => a.resourceId === handoffApptId);
    results.push({
      id: 'OFF-03',
      browser: browser.name,
      pass: lockRes.unlockedParts.length === 0 && handoffFlush[0]?.state === 'accepted' &&
            handoffAudit?.offlineAuthor === 'reception1' && handoffAudit?.transmittingUser === 'reception2',
      status: 'PASS',
      actual: `jsKeyRefsCleared=${lockRes.unlockedParts.length === 0} (not guaranteed physical memory zeroization), colleague sync=${handoffFlush[0]?.state}, audit author=${handoffAudit?.offlineAuthor} -> sender=${handoffAudit?.transmittingUser}`
    });

    // OFF-04: Forgotten local secret & recovery key + lost-device block
    await pcA.eval(`P00App.lockScreen()`);
    const wrongPass = await pcA.eval(`P00App.unlockOffline('reception1', 'WRONG-PASS')`);
    await pcA.eval(`P00App.loginAndSync('reception1', 'Rec1-Synthetic-Pass!')`);
    const recovered = await pcA.eval(`P00App.recoverWithServerKey('reception1', 'New-Synthetic-Pass!', 'reception')`);
    const unlockNewPass = await pcA.eval(`P00App.unlockOffline('reception1', 'New-Synthetic-Pass!')`);
    // Restore original password wrap so subsequent scenarios use standard synthetic password
    await pcA.eval(`P00App.recoverWithServerKey('reception1', 'Rec1-Synthetic-Pass!', 'reception')`);
    // Test blocked/lost device revocation on a dedicated lost device ID
    const activeDevId = await pcA.eval(`P00App.getDeviceId()`);
    const lostDevId = 'dev-lost-' + crypto.randomUUID().slice(0, 8);
    await pcA.eval(`P00App.setDeviceId('${lostDevId}')`);
    await fetch(`${BASE_URL}/api/v1/admin/block-device/${lostDevId}`, { method: 'POST' });
    const blockedRecovery = await pcA.eval(`P00App.recoverWithServerKey('reception1', 'Another-Pass!', 'reception')`);
    await pcA.eval(`P00App.setDeviceId('${activeDevId}')`);
    results.push({
      id: 'OFF-04',
      browser: browser.name,
      pass: !wrongPass.ok && recovered.ok && unlockNewPass.ok && !blockedRecovery.ok && blockedRecovery.status === 403,
      actual: `wrongPass=${wrongPass.reason}, recoveryOk=${recovered.ok}, unlockNewPass=${unlockNewPass.ok}, blockedDeviceStatus=${blockedRecovery.status}`
    });

    // OFF-05: Browser process kill & restart durability
    await pcA.eval(`P00App.loginAndSync('reception1', 'Rec1-Synthetic-Pass!')`);
    await pcA.setOffline(true);
    const restartApptId = crypto.randomUUID();
    const restartOpId = crypto.randomUUID();
    await pcA.eval(`P00App.queueOutbox('reception', '/api/v1/appointments/${restartApptId}', {
      operationId: '${restartOpId}', patientId: '00000000-0000-0000-0000-000000000002',
      patientName: 'Test Patient 002', chairNumber: 3, dentistName: 'Dr. Synthetic A',
      startUtc: '${dayRestart}T06:00:00Z', endUtc: '${dayRestart}T06:30:00Z',
      treatmentSummary: 'Filling', offlineAuthor: 'reception1', expectedVersion: 0
    }, '${restartOpId}')`);
    await pcA.close(); // Hard kill browser process!
    await pcA.launch(BASE_URL); // Relaunch same profile!
    const unlockAfterRestart = await pcA.eval(`P00App.unlockOffline('reception1', 'Rec1-Synthetic-Pass!')`);
    const outboxAfterRestart = await pcA.eval(`P00App.getOutboxSummary()`);
    const foundPending = outboxAfterRestart.some(o => o.operationId === restartOpId && o.state === 'pending');
    await pcA.eval(`P00App.loginAndSync('reception1', 'Rec1-Synthetic-Pass!')`);
    const flushAfterRestart = await pcA.eval(`P00App.flushOutbox()`);
    results.push({
      id: 'OFF-05',
      browser: browser.name,
      pass: unlockAfterRestart.ok && foundPending && flushAfterRestart.some(f => f.operationId === restartOpId && f.state === 'accepted'),
      status: 'PARTIAL',
      actual: `browserKillSurvived=${foundPending}, syncedAfterRelaunch=${flushAfterRestart.find(f => f.operationId === restartOpId)?.state} (OS reboot not tested)`
    });

    // OFF-06: Full 7-day synthetic dataset load & V18 latency (180ms RTT, 1.6 Mbps) + 7-day lock
    await pcA.setOffline(false, 180, 200000);
    const v18Sync = await pcA.eval(`P00App.loginAndSync('dentist1', 'Den1-Synthetic-Pass!')`);
    await pcA.setOffline(true);
    const readRec = await pcA.eval(`P00App.readPartition('reception')`);
    const readClin = await pcA.eval(`P00App.readPartition('clinical')`);
    await pcA.eval(`P00App.lockScreen()`);
    const eightDaysAgo = new Date(Date.now() - 8 * 86400 * 1000).toISOString();
    await pcA.eval(`P00App.setLastServerContactUtc('${eightDaysAgo}')`);
    const expiredLock = await pcA.eval(`P00App.unlockOffline('dentist1', 'Den1-Synthetic-Pass!')`);
    await pcA.setOffline(false, 0, -1);
    results.push({
      id: 'OFF-06',
      browser: browser.name,
      pass: v18Sync.ok && readRec.readMs <= 2000 && readRec.data.patients.length === 200 &&
            readRec.data.appointments.length >= 210 && readClin.data.notes.length >= 40 &&
            !expiredLock.ok && expiredLock.reason === 'offline_7_day_lock',
      status: 'PARTIAL',
      actual: `simulatedV18Sync=${v18Sync.syncMs}ms (180ms/1.6Mbps; real Kathmandu link unmeasured), offlineRead=${readRec.readMs}ms (200 patients, ${readRec.data.appointments.length} appts, ${readClin.data.notes.length} notes), 7-day lock=${expiredLock.reason}`
    });

    // OFF-07: Offline clinical note & exact-decimal payment
    await pcA.eval(`P00App.loginAndSync('dentist1', 'Den1-Synthetic-Pass!')`);
    await pcA.setOffline(true);
    const noteId = crypto.randomUUID();
    const noteOpId = crypto.randomUUID();
    await pcA.eval(`P00App.queueOutbox('clinical', '/api/v1/clinical/notes/${noteId}', {
      operationId: '${noteOpId}', patientId: '00000000-0000-0000-0000-000000000001',
      allergiesStatus: 'Penicillin', diagnosis: 'Tooth 36 pulpitis', noteText: 'Synthetic offline visit note',
      offlineAuthor: 'dentist1'
    }, '${noteOpId}')`);
    await pcA.setOffline(false);
    const noteFlush = await pcA.eval(`P00App.flushOutbox()`);
    await pcA.eval(`P00App.loginAndSync('reception1', 'Rec1-Synthetic-Pass!')`);
    await pcA.setOffline(true);
    const payId = crypto.randomUUID();
    const payOpId = crypto.randomUUID();
    const billId = crypto.randomUUID();
    await pcA.eval(`P00App.queueOutbox('reception', '/api/v1/billing/payments/${payId}', {
      operationId: '${payOpId}', billId: '${billId}', patientId: '00000000-0000-0000-0000-000000000001',
      amountNpr: 3000.00, method: 'QR', qrReference: 'QR-SYN-001', offlineAuthor: 'reception1'
    }, '${payOpId}')`);
    await pcA.setOffline(false);
    const payFlush = await pcA.eval(`P00App.flushOutbox()`);
    const payRes = payFlush.find(f => f.operationId === payOpId);
    results.push({
      id: 'OFF-07',
      browser: browser.name,
      pass: noteFlush.some(f => f.operationId === noteOpId && f.state === 'accepted') &&
            payRes?.state === 'accepted' && payRes?.receipt?.remainingBalanceNpr === 6000 &&
            Boolean(payRes?.receipt?.serverBillNumber?.startsWith('JDC-2026-')),
      actual: `note=${noteFlush.find(f => f.operationId === noteOpId)?.state}, bill=${payRes?.receipt?.serverBillNumber}, balance=NPR ${payRes?.receipt?.remainingBalanceNpr}`
    });

    // OFF-08: Lose-response fault injection & retry idempotency
    const retryPayId = crypto.randomUUID();
    const retryOpId = crypto.randomUUID();
    const retryBillId = crypto.randomUUID();
    await pcA.eval(`P00App.queueOutbox('reception', '/api/v1/billing/payments/${retryPayId}', {
      operationId: '${retryOpId}', billId: '${retryBillId}', patientId: '00000000-0000-0000-0000-000000000003',
      amountNpr: 3000.00, method: 'Cash', qrReference: null, offlineAuthor: 'reception1'
    }, '${retryOpId}')`);
    const dropAttempt = await pcA.eval(`P00App.flushOutbox({ faultDropResponse: true })`);
    const retryAttempt = await pcA.eval(`P00App.flushOutbox({ faultDropResponse: false })`);
    const retryRec = retryAttempt.find(f => f.operationId === retryOpId);
    results.push({
      id: 'OFF-08',
      browser: browser.name,
      pass: dropAttempt.some(d => d.operationId === retryOpId && d.state === 'pending_retry') &&
            retryRec?.state === 'accepted' && retryRec?.receipt?.idempotentReplay === true &&
            retryRec?.receipt?.remainingBalanceNpr === 6000,
      actual: `1st(drop)=${dropAttempt.find(d => d.operationId === retryOpId)?.state}, 2nd(retry)=${retryRec?.state}, idempotentReplay=${retryRec?.receipt?.idempotentReplay}, balance=NPR ${retryRec?.receipt?.remainingBalanceNpr}`
    });

    // OFF-09: Conflicting chair booking across 2 disconnected PCs (PC-A & PC-B)
    await pcB.launch(BASE_URL);
    await pcB.eval(`P00App.loginAndSync('reception2', 'Rec2-Synthetic-Pass!')`);
    await pcA.setOffline(true);
    await pcB.setOffline(true);
    const slotStart = `2026-12-31T08:${browser.name === 'Chrome' ? '00' : '30'}:00Z`;
    const slotEnd = `2026-12-31T08:${browser.name === 'Chrome' ? '30' : '59'}:00Z`;
    const clashA = crypto.randomUUID(), opA = crypto.randomUUID();
    const clashB = crypto.randomUUID(), opB = crypto.randomUUID();
    await pcA.eval(`P00App.queueOutbox('reception', '/api/v1/appointments/${clashA}', {
      operationId: '${opA}', patientId: '00000000-0000-0000-0000-000000000004',
      patientName: 'Test Patient 004', chairNumber: 1, dentistName: 'Dr. Synthetic A',
      startUtc: '${slotStart}', endUtc: '${slotEnd}', treatmentSummary: 'Cleaning', offlineAuthor: 'reception1', expectedVersion: 0
    }, '${opA}')`);
    await pcB.eval(`P00App.queueOutbox('reception', '/api/v1/appointments/${clashB}', {
      operationId: '${opB}', patientId: '00000000-0000-0000-0000-000000000005',
      patientName: 'Test Patient 005', chairNumber: 1, dentistName: 'Dr. Synthetic A',
      startUtc: '${slotStart}', endUtc: '${slotEnd}', treatmentSummary: 'Filling', offlineAuthor: 'reception2', expectedVersion: 0
    }, '${opB}')`);
    await pcA.setOffline(false);
    const resA = (await pcA.eval(`P00App.flushOutbox()`)).find(f => f.operationId === opA);
    await pcB.setOffline(false);
    const resB = (await pcB.eval(`P00App.flushOutbox()`)).find(f => f.operationId === opB);
    results.push({
      id: 'OFF-09',
      browser: browser.name,
      pass: resA?.state === 'accepted' && resB?.status === 409 && resB?.state === 'conflict' &&
            resB?.receipt?.conflictWith?.appointmentId === clashA,
      status: 'PARTIAL',
      actual: `inMemoryConflict: PC-A=${resA?.state}, PC-B=${resB?.state} (HTTP ${resB?.status}, conflictWith=${resB?.receipt?.conflictWith?.patientName}; PostgreSQL 18 btree_gist not yet proven)`
    });

    // OFF-10 + NEG-06: Actual Service Worker v1 -> v2 activation + IndexedDB schema upgrade with queued outbox
    const swBefore = await pcA.eval(`caches.keys()`);
    await pcA.setOffline(true);
    const upgOps = [];
    for (let i = 0; i < 3; i++) {
      const id = crypto.randomUUID(), op = crypto.randomUUID();
      upgOps.push(op);
      await pcA.eval(`P00App.queueOutbox('reception', '/api/v1/appointments/${id}', {
        operationId: '${op}', patientId: '00000000-0000-0000-0000-00000000001${i}',
        patientName: 'Test Patient 01${i}', chairNumber: ${i + 1}, dentistName: 'Dr. Synthetic A',
        startUtc: '2027-${upgMonth}-0${i + 1}T05:00:00Z', endUtc: '2027-${upgMonth}-0${i + 1}T05:30:00Z',
        treatmentSummary: 'Upgrade test', offlineAuthor: 'reception1', expectedVersion: 0
      }, '${op}')`);
    }
    await fetch(`${BASE_URL}/api/v1/admin/sw-version/2`, { method: 'POST' });
    const migration = await pcA.eval(`P00App.upgradeSchemaToV2()`);
    await pcA.setOffline(false);
    const swActivation = await pcA.eval(`P00App.activateSwUpdate()`);
    const upgFlush = await pcA.eval(`P00App.flushOutbox({ clientVersion: '1.0' })`);
    const allAccepted = upgOps.every(op => upgFlush.some(f => f.operationId === op && f.state === 'accepted'));
    results.push({
      id: 'OFF-10',
      browser: browser.name,
      pass: migration.dbVersion === 2 && migration.preservedOutboxCount >= 3 && allAccepted,
      status: 'PASS',
      actual: `schema v${migration.dbVersion}, preserved=${migration.preservedOutboxCount}, 3/3 v1 queued ops accepted by v2=${allAccepted}`
    });
    results.push({
      id: 'NEG-06',
      browser: browser.name,
      pass: swBefore.includes('p00-proof-cache-v1') && swActivation.ok &&
            swActivation.caches.includes('p00-proof-cache-v2') && !swActivation.caches.includes('p00-proof-cache-v1'),
      status: 'PASS',
      actual: `swBefore=[${swBefore.join(',')}], swAfter=[${swActivation.caches.join(',')}], activated=${swActivation.ok}`
    });

    // NEG-01a: Successful direct dentist -> receptionist online switching (no manual lockScreen())
    await pcA.eval(`P00App.loginAndSync('dentist1', 'Den1-Synthetic-Pass!')`);
    await pcA.eval(`P00App.loginAndSync('reception1', 'Rec1-Synthetic-Pass!')`);
    const negRoleLocal = await pcA.eval(`P00App.readPartition('clinical')`);
    const negRoleApiStatus = await pcA.eval(`fetch('/api/v1/clinical/notes/${crypto.randomUUID()}', {
      method: 'PUT', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ operationId: '${crypto.randomUUID()}', patientId: '00000000-0000-0000-0000-000000000001',
        allergiesStatus: 'None', diagnosis: 'Unauthorized', noteText: 'Should fail', offlineAuthor: 'reception1' })
    }).then(r => r.status)`);
    results.push({
      id: 'NEG-01a',
      browser: browser.name,
      pass: !negRoleLocal.ok && negRoleApiStatus === 403,
      status: 'PASS',
      actual: `direct dentist->reception online switch: localClinical=${negRoleLocal.reason}, clinicalApiStatus=${negRoleApiStatus}`
    });

    // NEG-01b: Failed online switching from authenticated dentist (JDC-SEC-003)
    await pcA.eval(`P00App.loginAndSync('dentist1', 'Den1-Synthetic-Pass!')`);
    const failedSwitch = await pcA.eval(`P00App.loginAndSync('reception1', 'WRONG-ONLINE-PASS')`);
    const clinAfterFailedOnline = await pcA.eval(`P00App.readPartition('clinical')`);
    const apiNoteAfterFailedOnline = await pcA.eval(`fetch('/api/v1/clinical/notes/${crypto.randomUUID()}', {
      method: 'PUT', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ operationId: '${crypto.randomUUID()}', patientId: '00000000-0000-0000-0000-000000000001',
        allergiesStatus: 'None', diagnosis: 'Stale cookie', noteText: 'Must be 401', offlineAuthor: 'dentist1' })
    }).then(r => r.status)`);
    const apiCopyAfterFailedOnline = await pcA.eval(`fetch('/api/v1/offline-copy').then(r => r.status)`);
    results.push({
      id: 'NEG-01b',
      browser: browser.name,
      pass: !failedSwitch.ok && failedSwitch.status === 401 && !clinAfterFailedOnline.ok &&
            apiNoteAfterFailedOnline === 401 && apiCopyAfterFailedOnline === 401,
      status: 'PASS',
      actual: `failed online switch from dentist: loginStatus=${failedSwitch.status}, localClinical=${clinAfterFailedOnline.reason}, clinicalApi=${apiNoteAfterFailedOnline}, offlineCopyApi=${apiCopyAfterFailedOnline}`
    });

    // NEG-01c: Direct offline role switching (dentist unlocked -> reception unlockOffline without manual lockScreen())
    await pcA.eval(`P00App.loginAndSync('dentist1', 'Den1-Synthetic-Pass!')`);
    await pcA.setOffline(true);
    const offlineSwitch = await pcA.eval(`P00App.unlockOffline('reception1', 'Rec1-Synthetic-Pass!')`);
    const clinAfterOfflineSwitch = await pcA.eval(`P00App.readPartition('clinical')`);
    const recAfterOfflineSwitch = await pcA.eval(`P00App.readPartition('reception')`);
    results.push({
      id: 'NEG-01c',
      browser: browser.name,
      pass: offlineSwitch.ok && !clinAfterOfflineSwitch.ok && recAfterOfflineSwitch.ok,
      status: 'PASS',
      actual: `direct offline dentist->reception switch: opened=[${offlineSwitch.openedParts?.join(',')}], localClinical=${clinAfterOfflineSwitch.reason}, localReceptionOk=${recAfterOfflineSwitch.ok}`
    });

    // NEG-01d: Failed offline unlocking while previous dentist account was unlocked
    await pcA.eval(`P00App.unlockOffline('dentist1', 'Den1-Synthetic-Pass!')`);
    const failedOfflineUnlock = await pcA.eval(`P00App.unlockOffline('reception1', 'WRONG-OFFLINE-PASS')`);
    const clinAfterFailedOffline = await pcA.eval(`P00App.readPartition('clinical')`);
    const recAfterFailedOffline = await pcA.eval(`P00App.readPartition('reception')`);
    await pcA.setOffline(false);
    await pcA.eval(`P00App.loginAndSync('reception1', 'Rec1-Synthetic-Pass!')`);
    results.push({
      id: 'NEG-01d',
      browser: browser.name,
      pass: !failedOfflineUnlock.ok && !clinAfterFailedOffline.ok && !recAfterFailedOffline.ok,
      status: 'PASS',
      actual: `failed offline unlock from unlocked dentist: reason=${failedOfflineUnlock.reason}, localClinical=${clinAfterFailedOffline.reason}, localReception=${recAfterFailedOffline.reason}`
    });

    // NEG-02: Encrypted sync receipts negative test (no plaintext bill number or conflict patient name in IndexedDB)
    const rawOutboxAfterSync = await pcA.eval(`P00App.inspectRawIndexedDbText()`);
    const receiptLeaks = ['JDC-2026-', 'Test Patient 004', 'remainingBalanceNpr', 'conflictWith'].filter(s => rawOutboxAfterSync.includes(s));
    const hasEncryptedReceipt = rawOutboxAfterSync.includes('"encryptedReceipt"');
    results.push({
      id: 'NEG-02',
      browser: browser.name,
      pass: receiptLeaks.length === 0 && hasEncryptedReceipt,
      status: 'PASS',
      actual: `plaintextReceiptLeaks=${receiptLeaks.length}, encryptedReceiptPresent=${hasEncryptedReceipt}`
    });

    // NEG-04: Recovery authorization negative test (unauth 401, cross-role GET 403, cross-role POST 403)
    const negDevId = await pcA.eval(`P00App.getDeviceId()`);
    const crossRoleRecGet = await pcA.eval(`fetch('/api/v1/recovery-key/${negDevId}/clinical').then(r => r.status)`);
    const crossRoleRecPost = await pcA.eval(`fetch('/api/v1/recovery-key', {
      method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ deviceId: '${negDevId}', part: 'clinical', wrappedKeyBase64: 'ZmFrZQ==' })
    }).then(r => r.status)`);
    await pcA.eval(`fetch('/api/v1/auth/logout', { method: 'POST' })`);
    const unauthRecGet = await pcA.eval(`fetch('/api/v1/recovery-key/${negDevId}/reception').then(r => r.status)`);
    results.push({
      id: 'NEG-04',
      browser: browser.name,
      pass: unauthRecGet === 401 && crossRoleRecGet === 403 && crossRoleRecPost === 403,
      status: 'PASS',
      actual: `unauthGet=${unauthRecGet}, receptionGetClinical=${crossRoleRecGet}, receptionPostClinical=${crossRoleRecPost}`
    });

    // NEG-05: Operation-ID payload mismatch negative test (same operationId with modified amount -> HTTP 409)
    await pcA.eval(`P00App.loginAndSync('reception1', 'Rec1-Synthetic-Pass!')`);
    const mmPayId = crypto.randomUUID(), mmOpId = crypto.randomUUID(), mmBillId = crypto.randomUUID();
    const mmFirst = await pcA.eval(`fetch('/api/v1/billing/payments/${mmPayId}', {
      method: 'PUT', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ operationId: '${mmOpId}', billId: '${mmBillId}', patientId: '00000000-0000-0000-0000-000000000006',
        amountNpr: 3000.00, method: 'Cash', qrReference: null, offlineAuthor: 'reception1' })
    }).then(async r => ({ status: r.status, body: await r.json() }))`);
    const mmSecond = await pcA.eval(`fetch('/api/v1/billing/payments/${mmPayId}', {
      method: 'PUT', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ operationId: '${mmOpId}', billId: '${mmBillId}', patientId: '00000000-0000-0000-0000-000000000006',
        amountNpr: 5000.00, method: 'Cash', qrReference: null, offlineAuthor: 'reception1' })
    }).then(async r => ({ status: r.status, body: await r.json() }))`);
    results.push({
      id: 'NEG-05',
      browser: browser.name,
      pass: mmFirst.status === 200 && mmSecond.status === 409 && mmSecond.body?.state === 'operation_id_payload_mismatch',
      status: 'PASS',
      actual: `1st=${mmFirst.status} (${mmFirst.body?.state}), tamperedReplay=${mmSecond.status} (${mmSecond.body?.state})`
    });

    // NEG-03: Offline eviction negative test (delete IndexedDB offline -> client detects eviction & warns)
    await pcA.setOffline(true);
    const evictRes = await pcA.eval(`P00App.simulateStorageEviction()`);
    await pcA.setOffline(false);
    const resyncAfterEvict = await pcA.eval(`P00App.loginAndSync('reception1', 'Rec1-Synthetic-Pass!')`);
    results.push({
      id: 'NEG-03',
      browser: browser.name,
      pass: evictRes.evicted === true && Boolean(evictRes.warning) && resyncAfterEvict.ok,
      status: 'PASS',
      actual: `evictedDetected=${evictRes.evicted}, warning="${evictRes.warning}", resyncOk=${resyncAfterEvict.ok}`
    });
  } finally {
    await pcA.close();
    await pcB.close();
    try { fs.rmSync(profileA, { recursive: true, force: true }); } catch {}
    try { fs.rmSync(profileB, { recursive: true, force: true }); } catch {}
  }
  return results;
}

async function main() {
  console.log('Starting .NET 10 P00 proof server...');
  const server = spawn('dotnet', ['bin/Debug/net10.0/P00ProofServer.dll', '--urls', BASE_URL], {
    cwd: SERVER_DIR,
    stdio: ['ignore', 'pipe', 'pipe']
  });
  let serverErr = '';
  server.stderr.on('data', d => { serverErr += d.toString(); });

  try {
    await waitForHttp(`${BASE_URL}/api/v1/proof/stats`, 25000);
    console.log(`Server ready at ${BASE_URL}. Browsers: ${BROWSERS.map(b => b.name).join(', ')}`);

    const allResults = [];
    let port = 9222;
    for (const b of BROWSERS) {
      await fetch(`${BASE_URL}/api/v1/admin/sw-version/1`, { method: 'POST' });
      try {
        const res = await runSuiteForBrowser(b, port);
        for (const r of res) {
          const tag = !r.pass ? 'FAIL' : (r.status ?? 'PASS');
          console.log(`[${tag}] ${r.id} (${r.browser}): ${r.actual}`);
        }
        allResults.push(...res);
      } catch (err) {
        console.error(`[ERROR] ${b.name} suite failed:`, err.message);
        allResults.push({ id: 'SUITE', browser: b.name, pass: false, actual: err.message });
      }
      port += 10;
    }

    const fullPass = allResults.filter(r => r.pass && (r.status ?? 'PASS') === 'PASS');
    const partial = allResults.filter(r => r.pass && r.status === 'PARTIAL');
    const failed = allResults.filter(r => !r.pass);
    const summary = {
      total: allResults.length,
      pass: fullPass.length,
      partial: partial.length,
      fail: failed.length
    };
    const outPath = path.resolve('proofs/p00-offline-proof/proof-results.json');
    fs.writeFileSync(outPath, JSON.stringify({ runUtc: new Date().toISOString(), summary, results: allResults }, null, 2));

    console.log(`\nSummary: ${summary.pass} PASS, ${summary.partial} PARTIAL, ${summary.fail} FAIL (${summary.total} executed).`);
    process.exitCode = failed.length > 0 ? 1 : 0;
  } catch (err) {
    console.error('Proof run failed:', err);
    if (serverErr) console.error('Server stderr:', serverErr);
    process.exitCode = 1;
  } finally {
    server.kill('SIGKILL');
  }
}

main();
