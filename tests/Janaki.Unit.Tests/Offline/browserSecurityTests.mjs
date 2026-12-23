import test from "node:test";
import assert from "node:assert/strict";
import http from "node:http";
import fs from "node:fs";
import path from "node:path";
import os from "node:os";
import { spawn } from "node:child_process";

const JS_ROOT = path.resolve("src/Janaki.Clinic.Client/wwwroot/js");
const CHROME_CANDIDATES = [
  "C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe",
  "C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe",
  "/usr/bin/google-chrome",
  "/usr/bin/chromium",
  "/usr/bin/chromium-browser"
];

function findBrowserExecutable() {
  return CHROME_CANDIDATES.find((p) => fs.existsSync(p)) ?? null;
}

function startStaticServer() {
  return new Promise((resolve) => {
    const server = http.createServer((req, res) => {
      if (req.url === "/harness.html") {
        res.writeHead(200, { "Content-Type": "text/html; charset=utf-8" });
        res.end("<!doctype html><html><body><h1>WP06 Synthetic Harness</h1></body></html>");
        return;
      }
      if (req.url?.startsWith("/js/") && req.url.endsWith(".js")) {
        const file = path.join(JS_ROOT, path.basename(req.url));
        if (fs.existsSync(file)) {
          res.writeHead(200, { "Content-Type": "text/javascript; charset=utf-8" });
          res.end(fs.readFileSync(file));
          return;
        }
      }
      res.writeHead(404);
      res.end("not_found");
    });
    server.listen(0, "127.0.0.1", () => resolve({ server, url: `http://127.0.0.1:${server.address().port}` }));
  });
}

async function launchBrowser(executable) {
  const userDataDir = fs.mkdtempSync(path.join(os.tmpdir(), "janaki-wp06-chrome-"));
  const proc = spawn(executable, [
    "--headless=new",
    "--disable-gpu",
    "--no-sandbox",
    "--remote-debugging-port=0",
    `--user-data-dir=${userDataDir}`,
    "about:blank"
  ], { stdio: ["ignore", "pipe", "pipe"] });
  const wsUrl = await waitForDevToolsWs(proc);
  return { proc, wsUrl, userDataDir };
}

function waitForDevToolsWs(proc) {
  return new Promise((resolve, reject) => {
    const timer = setTimeout(() => reject(new Error("Timed out waiting for headless browser DevTools URL.")), 15000);
    proc.stderr.on("data", (chunk) => {
      const match = chunk.toString().match(/DevTools listening on (ws:\/\/[^\s]+)/);
      if (match) { clearTimeout(timer); resolve(match[1]); }
    });
    proc.on("exit", (code) => { clearTimeout(timer); reject(new Error(`Browser exited early (${code}).`)); });
  });
}

class CdpClient {
  constructor(ws) {
    this.ws = ws;
    this.nextId = 1;
    this.pending = new Map();
    ws.addEventListener("message", (ev) => {
      const msg = JSON.parse(ev.data);
      if (msg.id && this.pending.has(msg.id)) {
        const { resolve, reject } = this.pending.get(msg.id);
        this.pending.delete(msg.id);
        if (msg.error) reject(new Error(msg.error.message));
        else resolve(msg.result);
      }
    });
  }

  static async connect(wsUrl) {
    const ws = new WebSocket(wsUrl);
    await new Promise((resolve, reject) => {
      ws.addEventListener("open", resolve, { once: true });
      ws.addEventListener("error", reject, { once: true });
    });
    return new CdpClient(ws);
  }

  send(method, params = {}, sessionId = undefined) {
    const id = this.nextId++;
    const payload = sessionId ? { id, method, params, sessionId } : { id, method, params };
    return new Promise((resolve, reject) => {
      this.pending.set(id, { resolve, reject });
      this.ws.send(JSON.stringify(payload));
    });
  }

  async evalAsync(sessionId, expression) {
    const res = await this.send("Runtime.evaluate", { expression, awaitPromise: true, returnByValue: true }, sessionId);
    if (res.exceptionDetails) throw new Error(res.exceptionDetails.text + ": " + JSON.stringify(res.exceptionDetails.exception));
    return res.result?.value;
  }

  close() { this.ws.close(); }
}

const BROWSER_EXE = findBrowserExecutable();

test("Real headless Chromium: role-separated encrypted IndexedDB, reload durability, 7d purge, 5-failure lockout, cross-tab lock & eviction recovery", { skip: !BROWSER_EXE }, async () => {
  const { server, url } = await startStaticServer();
  const browser = await launchBrowser(BROWSER_EXE);
  const cdp = await CdpClient.connect(browser.wsUrl);
  try {
    const tabA = (await cdp.send("Target.createTarget", { url: `${url}/harness.html` })).targetId;
    const tabB = (await cdp.send("Target.createTarget", { url: `${url}/harness.html` })).targetId;
    const sA = (await cdp.send("Target.attachToTarget", { targetId: tabA, flatten: true })).sessionId;
    const sB = (await cdp.send("Target.attachToTarget", { targetId: tabB, flatten: true })).sessionId;
    await new Promise((r) => setTimeout(r, 400));

    // 1. Role-separated encrypted IndexedDB + zero plaintext PII + reload durability
    const setupResult = await cdp.evalAsync(sA, `(async () => {
      const store = await import('/js/offlineEncryptedStore.js');
      const db = await store.openOfflineDatabase(indexedDB);
      const now = Date.UTC(2027, 3, 1, 8, 0, 0);
      let clinicalDenied = false;
      try { await store.provisionPartition(db, crypto, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_CLINICAL, passphrase: 'SynthPin#2026', nowUtcMs: now }); }
      catch (e) { clinicalDenied = e.message === 'role_partition_denied'; }
      const { dek } = await store.provisionPartition(db, crypto, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, passphrase: 'SynthPin#2026', nowUtcMs: now });
      await store.putEncryptedCacheEntry(db, crypto, dek, { entryId: 'old-rec', partition: store.PARTITION_RECEPTION, ownerAccountId: 'acc-rec-1', cachedUtcMs: now, payload: { fullName: 'Synthetic Old Patient', phone: '+977-9800000011' } });
      await store.putEncryptedCacheEntry(db, crypto, dek, { entryId: 'fresh-rec', partition: store.PARTITION_RECEPTION, ownerAccountId: 'acc-rec-1', cachedUtcMs: now + 6 * 86400000, payload: { fullName: 'Synthetic Fresh Patient', phone: '+977-9800000022' } });
      await store.enqueueEncryptedOutbox(db, crypto, dek, { operationId: 'op-uuid-1', authorAccountId: 'acc-rec-1', partition: store.PARTITION_RECEPTION, expectedRowVersion: 1, createdUtcMs: now, payload: { action: 'book', patientName: 'Synthetic Outbox Patient' } });
      const rawCache = await new Promise((res) => { const r = db.transaction('read_cache', 'readonly').objectStore('read_cache').getAll(); r.onsuccess = () => res(r.result); });
      const rawOutbox = await new Promise((res) => { const r = db.transaction('sealed_outbox', 'readonly').objectStore('sealed_outbox').getAll(); r.onsuccess = () => res(r.result); });
      const dumped = JSON.stringify({ rawCache, rawOutbox });
      return { clinicalDenied, hasPlaintextPii: dumped.includes('Synthetic'), dekExtractable: dek.extractable };
    })()`);
    assert.equal(setupResult.clinicalDenied, true);
    assert.equal(setupResult.hasPlaintextPii, false);
    assert.equal(setupResult.dekExtractable, false);

    // 2. Reload Tab A and verify encrypted outbox survives reload + 7d purge preserves unsynced outbox + 24h expiry + clock rollback
    await cdp.send("Page.reload", {}, sA);
    await new Promise((r) => setTimeout(r, 400));
    const reloadAndPolicy = await cdp.evalAsync(sA, `(async () => {
      const store = await import('/js/offlineEncryptedStore.js');
      const db = await store.openOfflineDatabase(indexedDB);
      const base = Date.UTC(2027, 3, 1, 8, 0, 0);
      const expired = await store.unlockPartition(db, crypto, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, passphrase: 'SynthPin#2026', nowUtcMs: base + 25 * 3600000 });
      const rollback = await store.unlockPartition(db, crypto, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, passphrase: 'SynthPin#2026', nowUtcMs: base - 6 * 60000 });
      const unlocked = await store.unlockPartition(db, crypto, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, passphrase: 'SynthPin#2026', nowUtcMs: base + 3600000 });
      const outboxDec = await store.decryptOutboxEntry(db, crypto.subtle, unlocked.dek, { operationId: 'op-uuid-1', authorAccountId: 'acc-rec-1', partition: store.PARTITION_RECEPTION });
      const sweep = await store.runRetentionSweep(db, base + 8 * 86400000);
      return { expiredReason: expired.reason, rollbackReason: rollback.reason, unlocked: unlocked.unlocked, outboxPatient: outboxDec.payload.patientName, sweep };
    })()`);
    assert.equal(reloadAndPolicy.expiredReason, "offline_window_expired");
    assert.equal(reloadAndPolicy.rollbackReason, "clock_rollback_detected");
    assert.equal(reloadAndPolicy.unlocked, true);
    assert.equal(reloadAndPolicy.outboxPatient, "Synthetic Outbox Patient");
    assert.equal(reloadAndPolicy.sweep.purgedReadCacheCount, 1);
    assert.equal(reloadAndPolicy.sweep.preservedUnsyncedOutboxCount, 1);
    assert.equal(reloadAndPolicy.sweep.newOfflineWritesBlocked, true);
    assert.equal(reloadAndPolicy.sweep.bannerMessage, "Sync Required — Offline Window Expired");

    // 3. Real two-tab BroadcastChannel lock & account-switch propagation (Tab A -> Tab B without reload)
    await cdp.evalAsync(sB, `(async () => {
      const lock = await import('/js/offlineLockCoordinator.js');
      window.__tabBUnlocked = true;
      window.__tabBEvents = [];
      window.__tabBCoord = lock.createCrossTabLockCoordinator(window, 'tab-b', (ev) => { window.__tabBUnlocked = false; window.__tabBEvents.push(ev); });
    })()`);
    await cdp.evalAsync(sA, `(async () => {
      const lock = await import('/js/offlineLockCoordinator.js');
      const coord = lock.createCrossTabLockCoordinator(window, 'tab-a', () => {});
      await coord.lockNow();
      await coord.switchAccount('acc-rec-2');
      coord.dispose();
    })()`);
    await new Promise((r) => setTimeout(r, 200));
    const tabBState = await cdp.evalAsync(sB, `({ unlocked: window.__tabBUnlocked, events: window.__tabBEvents, lsKeys: Object.keys(localStorage).sort() })`);
    assert.equal(tabBState.unlocked, false);
    assert.equal(tabBState.events.some((e) => e.reason === "LOCK_NOW"), true);
    assert.equal(tabBState.events.some((e) => e.reason === "ACCOUNT_SWITCHED" && e.activeAccountId === "acc-rec-2"), true);
    assert.deepEqual(tabBState.lsKeys, ["janaki.lock.activeAccountId", "janaki.lock.epoch", "janaki.lock.state"]);

    // 4. 5-failure lockout preserves sealed outbox + ciphertext tamper & eviction recovery
    const lockoutAndRecovery = await cdp.evalAsync(sA, `(async () => {
      const store = await import('/js/offlineEncryptedStore.js');
      const db = await store.openOfflineDatabase(indexedDB);
      const base = Date.UTC(2027, 3, 1, 8, 0, 0);
      // Tamper fresh-rec ciphertext and test corruption detection
      const okUnlock = await store.unlockPartition(db, crypto, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, passphrase: 'SynthPin#2026', nowUtcMs: base + 7200000 });
      const rec = await new Promise((res) => { const r = db.transaction('read_cache', 'readonly').objectStore('read_cache').get('fresh-rec'); r.onsuccess = () => res(r.result); });
      rec.ciphertextB64 = rec.ciphertextB64.slice(0, -2) + (rec.ciphertextB64.endsWith('AA') ? 'BB' : 'AA');
      await new Promise((res) => { const r = db.transaction('read_cache', 'readwrite').objectStore('read_cache').put(rec); r.onsuccess = () => res(); });
      const tamperCheck = await store.getDecryptedCacheEntry(db, crypto.subtle, okUnlock.dek, { entryId: 'fresh-rec', partition: store.PARTITION_RECEPTION, ownerAccountId: 'acc-rec-1' });
      // Trigger 5 consecutive failed unlocks
      let fifth = null;
      for (let i = 0; i < 5; i += 1) {
        fifth = await store.unlockPartition(db, crypto, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, passphrase: 'WrongPin#' + i, nowUtcMs: base + 7200000 + i * 1000 });
      }
      const afterLockoutValidPin = await store.unlockPartition(db, crypto, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, passphrase: 'SynthPin#2026', nowUtcMs: base + 7300000 });
      const outboxCount = (await new Promise((res) => { const r = db.transaction('sealed_outbox', 'readonly').objectStore('sealed_outbox').getAll(); r.onsuccess = () => res(r.result); })).length;
      // Simulate storage eviction of key_partitions
      await new Promise((res) => { const r = db.transaction('key_partitions', 'readwrite').objectStore('key_partitions').clear(); r.onsuccess = () => res(); });
      const afterEviction = await store.unlockPartition(db, crypto, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, passphrase: 'SynthPin#2026', nowUtcMs: base + 7400000 });
      return { tamperReason: tamperCheck.reason, fifthReason: fifth.reason, afterLockoutReason: afterLockoutValidPin.reason, outboxCount, evictionReason: afterEviction.reason };
    })()`);
    assert.equal(lockoutAndRecovery.tamperReason, "storage_evicted_or_corrupted");
    assert.equal(lockoutAndRecovery.fifthReason, "local_unlock_locked_out");
    assert.equal(lockoutAndRecovery.afterLockoutReason, "local_unlock_locked_out");
    assert.equal(lockoutAndRecovery.outboxCount, 1);
    assert.equal(lockoutAndRecovery.evictionReason, "storage_evicted_or_missing");
  } finally {
    try { await cdp.send("Browser.close"); } catch { /* ignore */ }
    cdp.close();
    browser.proc.kill();
    server.close();
    try { fs.rmSync(browser.userDataDir, { recursive: true, force: true, maxRetries: 5, retryDelay: 150 }); } catch { /* best-effort temp cleanup */ }
  }
});
