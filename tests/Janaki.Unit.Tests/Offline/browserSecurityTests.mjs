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

test("Adversarial two-tab headless Chromium: mandatory lock coordinator, non-extending rotation, persistent clock rollback across reload/tabs & WebCrypto ES256 receipts", { skip: !BROWSER_EXE }, async () => {
  const { server, url } = await startStaticServer();
  const browser = await launchBrowser(BROWSER_EXE);
  const cdp = await CdpClient.connect(browser.wsUrl);
  try {
    const tabA = (await cdp.send("Target.createTarget", { url: `${url}/harness.html` })).targetId;
    const tabB = (await cdp.send("Target.createTarget", { url: `${url}/harness.html` })).targetId;
    const sA = (await cdp.send("Target.attachToTarget", { targetId: tabA, flatten: true })).sessionId;
    const sB = (await cdp.send("Target.attachToTarget", { targetId: tabB, flatten: true })).sessionId;
    await new Promise((r) => setTimeout(r, 400));

    // Task 1: Mandatory lock coordinator + provisioning + outbox + duplicate opId
    const task1 = await cdp.evalAsync(sA, `(async () => {
      const store = await import('/js/offlineEncryptedStore.js');
      const lock = await import('/js/offlineLockCoordinator.js');
      const db = await store.openOfflineDatabase(indexedDB);
      const base = Date.UTC(2027, 3, 1, 8, 0, 0);
      let missingCoordBlocked = false;
      try { await store.provisionPartition(db, window, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, passphrase: 'SynthPin#2026', nowUtcMs: base }); }
      catch (e) { missingCoordBlocked = e.message === 'lock_coordinator_required'; }
      window.__coordA = lock.createCrossTabLockCoordinator(window, 'tab-a', () => window.__sessionA?.clear());
      window.__sessionA = await store.provisionPartition(db, window, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, passphrase: 'SynthPin#2026', nowUtcMs: base, lockCoordinator: window.__coordA });
      // Simulate re-unlocking 3 hours later (within 24h window, avoiding 10m idle timeout)
      const u3h = await store.unlockPartition(db, window, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, passphrase: 'SynthPin#2026', nowUtcMs: base + 3 * 3600000, lockCoordinator: window.__coordA });
      window.__sessionA = u3h.session;
      await store.putEncryptedCacheEntry(db, window, window.__sessionA, { entryId: 'rec-1', cachedUtcMs: base, payload: { fullName: 'Synthetic Patient 1' }, nowUtcMs: base + 3 * 3600000 });
      const enq = await store.enqueueEncryptedOutbox(db, window, window.__sessionA, { operationId: '22222222-2222-2222-2222-222222222222', expectedRowVersion: 1, createdUtcMs: base, payload: { action: 'book', note: 'Original' }, nowUtcMs: base + 3 * 3600000 });
      const dup = await store.enqueueEncryptedOutbox(db, window, window.__sessionA, { operationId: '22222222-2222-2222-2222-222222222222', expectedRowVersion: 2, createdUtcMs: base, payload: { action: 'book', note: 'Dup' }, nowUtcMs: base + 3 * 3600000 });
      return { missingCoordBlocked, enqOk: enq.ok, dupReason: dup.reason };
    })()`);
    assert.equal(task1.missingCoordBlocked, true);
    assert.equal(task1.enqOk, true);
    assert.equal(task1.dupReason, "duplicate_operation_id");

    // Task 2: Passphrase rotation preserves original lastOnlineAuthUtcMs & fails after 24h expiry while preserving outbox
    const task2 = await cdp.evalAsync(sA, `(async () => {
      const store = await import('/js/offlineEncryptedStore.js');
      const db = await store.openOfflineDatabase(indexedDB);
      const base = Date.UTC(2027, 3, 1, 8, 0, 0);
      const rotAt3h = await store.rotatePartitionPassphrase(db, window, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, currentPassphrase: 'SynthPin#2026', newPassphrase: 'RotatedPin#2026', nowUtcMs: base + 3 * 3600000 + 1000, lockCoordinator: window.__coordA });
      // Must STILL expire at base + 24h + 1s (not base + 27h!)
      const rotAfter24h = await store.rotatePartitionPassphrase(db, window, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, currentPassphrase: 'RotatedPin#2026', newPassphrase: 'BypassPin#2026', nowUtcMs: base + 24 * 3600000 + 1000, lockCoordinator: window.__coordA });
      const unlockAfter24h = await store.unlockPartition(db, window, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, passphrase: 'RotatedPin#2026', nowUtcMs: base + 24 * 3600000 + 1000, lockCoordinator: window.__coordA });
      const outboxStillIntact = (await new Promise((res) => { const r = db.transaction('sealed_outbox', 'readonly').objectStore('sealed_outbox').getAll(); r.onsuccess = () => res(r.result); })).length;
      return { rotAt3hOk: rotAt3h.rotated, rotAfter24hReason: rotAfter24h.reason, unlockAfter24hReason: unlockAfter24h.reason, outboxStillIntact };
    })()`);
    assert.equal(task2.rotAt3hOk, true);
    assert.equal(task2.rotAfter24hReason, "offline_window_expired");
    assert.equal(task2.unlockAfter24hReason, "offline_window_expired");
    assert.equal(task2.outboxStillIntact, 1);

    // Task 3: Persistent clock rollback protection across reload and across tabs (Tab A persisted T+3h+1s; reload Tab A & test Tab B at T+3h-6m -> refused; stale tab at T+3h-2m does not regress anchor)
    await cdp.send("Page.reload", {}, sA);
    await new Promise((r) => setTimeout(r, 350));
    const task3 = await cdp.evalAsync(sB, `(async () => {
      const store = await import('/js/offlineEncryptedStore.js');
      const lock = await import('/js/offlineLockCoordinator.js');
      const db = await store.openOfflineDatabase(indexedDB);
      const base = Date.UTC(2027, 3, 1, 8, 0, 0);
      window.__coordB = lock.createCrossTabLockCoordinator(window, 'tab-b', () => window.__sessionB?.clear());
      const rolledBack = await store.unlockPartition(db, window, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, passphrase: 'RotatedPin#2026', nowUtcMs: base + 3 * 3600000 - 6 * 60000, lockCoordinator: window.__coordB });
      const withinTolerance = await store.unlockPartition(db, window, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, passphrase: 'RotatedPin#2026', nowUtcMs: base + 3 * 3600000 - 2 * 60000, lockCoordinator: window.__coordB });
      window.__sessionB = withinTolerance.session;
      const anchorAfterStale = await new Promise((res) => { const r = db.transaction('key_partitions', 'readonly').objectStore('key_partitions').get(store.CLOCK_ANCHOR_KEY); r.onsuccess = () => res(r.result.lastObservedUtcMs); });
      const readOk = await store.getDecryptedCacheEntry(db, window, window.__sessionB, { entryId: 'rec-1', nowUtcMs: base + 3 * 3600000 + 2000 });
      return { rolledBackReason: rolledBack.reason, withinToleranceOk: withinTolerance.unlocked, anchorNotRegressed: anchorAfterStale >= base + 3 * 3600000 + 1000, readName: readOk.payload?.fullName };
    })()`);
    assert.equal(task3.rolledBackReason, "clock_rollback_detected");
    assert.equal(task3.withinToleranceOk, true);
    assert.equal(task3.anchorNotRegressed, true);
    assert.equal(task3.readName, "Synthetic Patient 1");

    // Cross-tab lock propagation clears Tab B's real CryptoKey DEK without reload
    await cdp.evalAsync(sA, `(async () => {
      const lock = await import('/js/offlineLockCoordinator.js');
      const c = lock.createCrossTabLockCoordinator(window, 'tab-a', () => {});
      await c.lockNow();
      c.dispose();
    })()`);
    await new Promise((r) => setTimeout(r, 150));
    const tabBLocked = await cdp.evalAsync(sB, `({ dekNull: window.__sessionB.dek === null })`);
    assert.equal(tabBLocked.dekNull, true);

    // Task 4: Real Chrome WebCrypto ES256 receipt verification (valid + tampered)
    const task4 = await cdp.evalAsync(sA, `(async () => {
      const verifier = await import('/js/offlineReceiptVerifier.js');
      const pair = await crypto.subtle.generateKey({ name: 'ECDSA', namedCurve: 'P-256' }, true, ['sign', 'verify']);
      const jwk = await crypto.subtle.exportKey('jwk', pair.publicKey);
      const b64u = (b) => btoa(String.fromCharCode(...b)).replace(/\\+/g, '-').replace(/\\//g, '_').replace(/=+$/g, '');
      const payload = {
        actor_account_id: '11111111-1111-1111-1111-111111111111', device_id: 'Desk-01', key_id: 'k1',
        occurred_utc: '2027-03-10T08:15:30.123456Z', operation_id: '22222222-2222-2222-2222-222222222222',
        outcome: 'accepted', server_row_version: '42', sync_receipt_id: '33333333-3333-3333-3333-333333333333'
      };
      const bytes = new TextEncoder().encode(JSON.stringify(payload));
      const sig = new Uint8Array(await crypto.subtle.sign({ name: 'ECDSA', hash: 'SHA-256' }, pair.privateKey, bytes));
      const keyset = [{ key_id: 'k1', public_jwk: { kty: jwk.kty, crv: jwk.crv, x: jwk.x, y: jwk.y }, not_before_utc: '2027-03-01T00:00:00.000000Z', expires_utc: '2027-04-01T00:00:00.000000Z' }];
      const binding = { operationId: payload.operation_id, actorAccountId: payload.actor_account_id, deviceId: payload.device_id };
      const now = Date.parse('2027-03-10T08:16:00.000Z');
      const okRes = await verifier.applyReceiptToOutboxEntry(crypto.subtle, { operationId: payload.operation_id, authorAccountId: payload.actor_account_id, deviceId: payload.device_id, status: 'pending' }, { payload: b64u(bytes), signature: b64u(sig) }, keyset, binding, now);
      sig[0] ^= 0xff;
      const badRes = await verifier.applyReceiptToOutboxEntry(crypto.subtle, { operationId: payload.operation_id, authorAccountId: payload.actor_account_id, deviceId: payload.device_id, status: 'pending' }, { payload: b64u(bytes), signature: b64u(sig) }, keyset, binding, now);
      // Verify deleting __device_clock_anchor__ fails closed as corrupt_auth_metadata
      const store = await import('/js/offlineEncryptedStore.js');
      const lock = await import('/js/offlineLockCoordinator.js');
      const db = await store.openOfflineDatabase(indexedDB);
      await new Promise((res) => { const tx = db.transaction('key_partitions', 'readwrite'); tx.objectStore('key_partitions').delete(store.CLOCK_ANCHOR_KEY); tx.oncomplete = () => res(); });
      const coord = lock.createCrossTabLockCoordinator(window, 'tab-a-anchor', () => {});
      const missingAnchorRes = await store.unlockPartition(db, window, { accountId: 'acc-rec-1', roles: ['Receptionist'], partition: store.PARTITION_RECEPTION, passphrase: 'RotatedPin#2026', nowUtcMs: Date.UTC(2027, 3, 1, 12, 0, 0), lockCoordinator: coord });
      coord.dispose();
      return { okStatus: okRes.outboxEntry.status, okVersion: okRes.outboxEntry.serverRowVersion, badReason: badRes.reason, badStatus: badRes.outboxEntry.status, missingAnchorReason: missingAnchorRes.reason };
    })()`);
    assert.equal(task4.okStatus, "accepted");
    assert.equal(task4.okVersion, "42");
    assert.equal(task4.badReason, "invalid_signature");
    assert.equal(task4.badStatus, "pending");
    assert.equal(task4.missingAnchorReason, "corrupt_auth_metadata");
  } finally {
    try { await cdp.send("Browser.close"); } catch { /* ignore */ }
    cdp.close();
    browser.proc.kill();
    server.close();
    try { fs.rmSync(browser.userDataDir, { recursive: true, force: true, maxRetries: 5, retryDelay: 150 }); } catch { /* best-effort */ }
  }
});
