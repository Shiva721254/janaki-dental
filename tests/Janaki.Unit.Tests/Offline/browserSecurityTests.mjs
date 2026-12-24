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
        res.end("<!doctype html><html><body><h1>WP06 Adversarial Harness</h1></body></html>");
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
    "--headless=new", "--disable-gpu", "--no-sandbox",
    "--remote-debugging-port=0", `--user-data-dir=${userDataDir}`, "about:blank"
  ], { stdio: ["ignore", "pipe", "pipe"] });
  const wsUrl = await waitForDevToolsWs(proc);
  return { proc, wsUrl, userDataDir };
}

function waitForDevToolsWs(proc) {
  return new Promise((resolve, reject) => {
    const timer = setTimeout(() => reject(new Error("Timed out waiting for DevTools URL.")), 15000);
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

test("Adversarial two-tab headless Chromium: real CryptoKey sessions, AAD metadata tamper, duplicate opId, expired-outbox write block, rotation & epoch attacks", { skip: !BROWSER_EXE }, async () => {
  const { server, url } = await startStaticServer();
  const browser = await launchBrowser(BROWSER_EXE);
  const cdp = await CdpClient.connect(browser.wsUrl);
  try {
    const tabA = (await cdp.send("Target.createTarget", { url: `${url}/harness.html` })).targetId;
    const tabB = (await cdp.send("Target.createTarget", { url: `${url}/harness.html` })).targetId;
    const sA = (await cdp.send("Target.attachToTarget", { targetId: tabA, flatten: true })).sessionId;
    const sB = (await cdp.send("Target.attachToTarget", { targetId: tabB, flatten: true })).sessionId;
    await new Promise((r) => setTimeout(r, 400));

    // 1. Provision reception partition in Tab A, deny clinical, enqueue outbox, verify duplicate opId & reprovisioning protection
    const step1 = await cdp.evalAsync(sA, `(async () => {
      const store = await import('/js/offlineEncryptedStore.js');
      const lock = await import('/js/offlineLockCoordinator.js');
      const db = await store.openOfflineDatabase(indexedDB);
      const now = Date.UTC(2027, 3, 1, 8, 0, 0);
      window.__coordA = lock.createCrossTabLockCoordinator(window, 'tab-a', () => window.__sessionA?.clear());
      let clinicalDenied = false;
      try { await store.provisionPartition(db, window, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_CLINICAL, passphrase: 'SynthPin#2026', nowUtcMs: now, lockCoordinator: window.__coordA }); }
      catch (e) { clinicalDenied = e.message === 'role_partition_denied'; }
      window.__sessionA = await store.provisionPartition(db, window, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, passphrase: 'SynthPin#2026', nowUtcMs: now, lockCoordinator: window.__coordA });
      await store.putEncryptedCacheEntry(db, window, window.__sessionA, { entryId: 'rec-1', cachedUtcMs: now, payload: { fullName: 'Synthetic Patient 1' }, nowUtcMs: now });
      const enq1 = await store.enqueueEncryptedOutbox(db, window, window.__sessionA, { operationId: 'op-dup-1', expectedRowVersion: 1, createdUtcMs: now, payload: { action: 'book', note: 'Original' }, nowUtcMs: now });
      const enqDup = await store.enqueueEncryptedOutbox(db, window, window.__sessionA, { operationId: 'op-dup-1', expectedRowVersion: 2, createdUtcMs: now, payload: { action: 'book', note: 'Overwrite' }, nowUtcMs: now });
      let reprovBlocked = false;
      try { await store.provisionPartition(db, window, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, passphrase: 'NewPin#2026', nowUtcMs: now + 1000, lockCoordinator: window.__coordA }); }
      catch (e) { reprovBlocked = e.message === 'unsynced_outbox_exists_rekey_required'; }
      return { clinicalDenied, dekExtractable: window.__sessionA.dek.extractable, enq1Ok: enq1.ok, dupReason: enqDup.reason, reprovBlocked };
    })()`);
    assert.equal(step1.clinicalDenied, true);
    assert.equal(step1.dekExtractable, false);
    assert.equal(step1.enq1Ok, true);
    assert.equal(step1.dupReason, "duplicate_operation_id");
    assert.equal(step1.reprovBlocked, true);

    // 2. Real two-tab CryptoKey session: Tab B unlocks real DEK, reads cache, then Tab A locks & switches account -> Tab B loses real DEK and cannot decrypt!
    const tabBInit = await cdp.evalAsync(sB, `(async () => {
      const store = await import('/js/offlineEncryptedStore.js');
      const lock = await import('/js/offlineLockCoordinator.js');
      const db = await store.openOfflineDatabase(indexedDB);
      const now = Date.UTC(2027, 3, 1, 8, 1, 0);
      window.__dbB = db;
      window.__coordB = lock.createCrossTabLockCoordinator(window, 'tab-b', () => window.__sessionB?.clear());
      const res = await store.unlockPartition(db, window, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, passphrase: 'SynthPin#2026', nowUtcMs: now, lockCoordinator: window.__coordB });
      window.__sessionB = res.session;
      const readBeforeLock = await store.getDecryptedCacheEntry(db, window, window.__sessionB, { entryId: 'rec-1', nowUtcMs: now });
      return { unlocked: res.unlocked, beforeLockName: readBeforeLock.payload?.fullName };
    })()`);
    assert.equal(tabBInit.unlocked, true);
    assert.equal(tabBInit.beforeLockName, "Synthetic Patient 1");

    await cdp.evalAsync(sA, `window.__coordA.lockNow()`);
    await new Promise((r) => setTimeout(r, 150));
    const tabBAfterLock = await cdp.evalAsync(sB, `(async () => {
      const store = await import('/js/offlineEncryptedStore.js');
      const now = Date.UTC(2027, 3, 1, 8, 2, 0);
      const readAfterLock = await store.getDecryptedCacheEntry(window.__dbB, window, window.__sessionB, { entryId: 'rec-1', nowUtcMs: now });
      return { dekIsNull: window.__sessionB.dek === null, ok: readAfterLock.ok, reason: readAfterLock.reason };
    })()`);
    assert.equal(tabBAfterLock.dekIsNull, true);
    assert.equal(tabBAfterLock.ok, false);
    assert.equal(tabBAfterLock.reason, "session_locked");

    // 3. Adversarial epoch regression, corruption, account mismatch, inactivity timeout & passphrase rotation preserving outbox
    const step3 = await cdp.evalAsync(sB, `(async () => {
      const store = await import('/js/offlineEncryptedStore.js');
      const base = Date.UTC(2027, 3, 1, 8, 0, 0);
      const rotated = await store.rotatePartitionPassphrase(window.__dbB, window, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, currentPassphrase: 'SynthPin#2026', newPassphrase: 'RotatedPin#2026', nowUtcMs: base + 120000, lockCoordinator: window.__coordB });
      window.__sessionB = rotated;
      const outboxAfterRotate = await store.decryptOutboxEntry(window.__dbB, window, window.__sessionB, { operationId: 'op-dup-1', nowUtcMs: base + 130000 });
      // Regress epoch adversarially in localStorage -> must fail closed on next read
      localStorage.setItem('janaki.lock.epoch', '0');
      const afterRegress = await store.getDecryptedCacheEntry(window.__dbB, window, window.__sessionB, { entryId: 'rec-1', nowUtcMs: base + 140000 });
      // Re-unlock with new passphrase and test 10m idle enforcement before operation
      const rel = await store.unlockPartition(window.__dbB, window, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, passphrase: 'RotatedPin#2026', nowUtcMs: base + 150000, lockCoordinator: window.__coordB });
      const idleRead = await store.getDecryptedCacheEntry(window.__dbB, window, rel.session, { entryId: 'rec-1', nowUtcMs: base + 150000 + 10 * 60000 });
      return { rotatedNote: outboxAfterRotate.payload?.note, regressReason: afterRegress.reason, idleReason: idleRead.reason, idleDekCleared: rel.session.dek === null };
    })()`);
    assert.equal(step3.rotatedNote, "Original");
    assert.equal(step3.regressReason, "session_locked");
    assert.equal(step3.idleReason, "inactivity_timeout");
    assert.equal(step3.idleDekCleared, true);

    // 4. Tamper expectedRowVersion in IndexedDB -> AES-GCM AAD rejection; expired outbox blocks new writes; corrupt failure counter fails closed
    const step4 = await cdp.evalAsync(sA, `(async () => {
      const store = await import('/js/offlineEncryptedStore.js');
      const db = await store.openOfflineDatabase(indexedDB);
      const base = Date.UTC(2027, 3, 1, 8, 0, 0);
      const u = await store.unlockPartition(db, window, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, passphrase: 'RotatedPin#2026', nowUtcMs: base + 200000, lockCoordinator: window.__coordA });
      // Tamper expectedRowVersion on op-dup-1
      const row = await new Promise((res) => { const r = db.transaction('sealed_outbox', 'readonly').objectStore('sealed_outbox').get('op-dup-1'); r.onsuccess = () => res(r.result); });
      const origVer = row.expectedRowVersion;
      row.expectedRowVersion = 99;
      await new Promise((res) => { const tx = db.transaction('sealed_outbox', 'readwrite'); tx.objectStore('sealed_outbox').put(row); tx.oncomplete = () => res(); });
      const tamperRes = await store.decryptOutboxEntry(db, window, u.session, { operationId: 'op-dup-1', nowUtcMs: base + 210000 });
      // Restore valid version, age outbox > 7 days and test expired-outbox write block (within 7d unlock limit)
      row.expectedRowVersion = origVer;
      row.createdUtcMs = base - 8 * 86400000;
      await new Promise((res) => { const tx = db.transaction('sealed_outbox', 'readwrite'); tx.objectStore('sealed_outbox').put(row); tx.oncomplete = () => res(); });
      const blockedWrite = await store.enqueueEncryptedOutbox(db, window, u.session, { operationId: 'op-new-blocked', expectedRowVersion: 1, createdUtcMs: base + 220000, payload: { x: 1 }, nowUtcMs: base + 220000 });
      // Corrupt failedUnlockCount = -1 -> must fail closed as corrupt_auth_metadata
      const kp = await new Promise((res) => { const r = db.transaction('key_partitions', 'readonly').objectStore('key_partitions').get('acc-rec-1:reception_schedule'); r.onsuccess = () => res(r.result); });
      kp.failedUnlockCount = -1;
      await new Promise((res) => { const tx = db.transaction('key_partitions', 'readwrite'); tx.objectStore('key_partitions').put(kp); tx.oncomplete = () => res(); });
      const corruptUnlock = await store.unlockPartition(db, window, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, passphrase: 'RotatedPin#2026', nowUtcMs: base + 230000, lockCoordinator: window.__coordA });
      return { tamperReason: tamperRes.reason, blockedReason: blockedWrite.reason, corruptReason: corruptUnlock.reason };
    })()`);
    assert.equal(step4.tamperReason, "storage_evicted_or_corrupted");
    assert.equal(step4.blockedReason, "offline_window_expired_sync_required");
    assert.equal(step4.corruptReason, "corrupt_auth_metadata");
  } finally {
    try { await cdp.send("Browser.close"); } catch { /* ignore */ }
    cdp.close();
    browser.proc.kill();
    server.close();
    try { fs.rmSync(browser.userDataDir, { recursive: true, force: true, maxRetries: 5, retryDelay: 150 }); } catch { /* best-effort */ }
  }
});
