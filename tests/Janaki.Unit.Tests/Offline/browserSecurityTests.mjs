import test from "node:test";
import assert from "node:assert/strict";
import http from "node:http";
import fs from "node:fs";
import path from "node:path";
import os from "node:os";
import { spawn } from "node:child_process";

const JS_ROOT = path.resolve("src/Janaki.Clinic.Client/wwwroot/js");
const HARNESS_ROOT = path.resolve("tests/Janaki.Unit.Tests/Offline");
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

function resolveServedJsFile(url) {
  if (url?.startsWith("/js/") && url.endsWith(".js")) return path.join(JS_ROOT, path.basename(url));
  if (url === "/harness/browserHarnessScenarios.mjs") return path.join(HARNESS_ROOT, "browserHarnessScenarios.mjs");
  return null;
}

function sendStaticResponse(res, status, contentType, body) {
  res.writeHead(status, contentType ? { "Content-Type": contentType } : undefined);
  res.end(body);
}

function serveHarnessPage(res, delayMs) {
  const html = "<!doctype html><html><body><h1>WP06 Adversarial Harness</h1><script>window.__janakiHarnessDocument = crypto.randomUUID();</script></body></html>";
  setTimeout(() => sendStaticResponse(res, 200, "text/html; charset=utf-8", html), delayMs);
}

function handleStaticRequest(req, res, harnessDelayMs) {
  if (req.url === "/harness.html") {
    return serveHarnessPage(res, harnessDelayMs);
  }
  const file = resolveServedJsFile(req.url);
  if (file && fs.existsSync(file)) {
    return sendStaticResponse(res, 200, "text/javascript; charset=utf-8", fs.readFileSync(file));
  }
  sendStaticResponse(res, 404, null, "not_found");
}

function startStaticServer(harnessDelayMs = 0) {
  return new Promise((resolve) => {
    const server = http.createServer((req, res) => handleStaticRequest(req, res, harnessDelayMs));
    server.listen(0, "127.0.0.1", () => resolve({ server, url: `http://127.0.0.1:${server.address().port}` }));
  });
}

async function launchBrowser(executable) {
  const userDataDir = fs.mkdtempSync(path.join(os.tmpdir(), "janaki-wp06-chrome-"));
  const args = ["--headless=new", "--disable-gpu", "--no-sandbox", "--remote-debugging-port=0", `--user-data-dir=${userDataDir}`, "about:blank"];
  const proc = spawn(executable, args, { stdio: ["ignore", "pipe", "pipe"] });
  const wsUrl = await waitForDevToolsWs(proc);
  return { proc, wsUrl, userDataDir };
}

function onStderrChunk(chunk, timer, resolve) {
  const match = chunk.toString().match(/DevTools listening on (ws:\/\/[^\s]+)/);
  if (!match) return;
  clearTimeout(timer);
  resolve(match[1]);
}

function waitForDevToolsWs(proc) {
  return new Promise((resolve, reject) => {
    const timer = setTimeout(() => reject(new Error("Timed out waiting for DevTools URL.")), 15000);
    proc.stderr.on("data", (chunk) => onStderrChunk(chunk, timer, resolve));
    proc.on("exit", (code) => {
      clearTimeout(timer);
      reject(new Error(`Browser exited early (${code}).`));
    });
  });
}

function dispatchCdpMessage(pending, rawData) {
  const msg = JSON.parse(rawData);
  if (!msg.id || !pending.has(msg.id)) return;
  const { resolve, reject } = pending.get(msg.id);
  pending.delete(msg.id);
  if (msg.error) reject(new Error(msg.error.message));
  else resolve(msg.result);
}

class CdpClient {
  constructor(ws) {
    this.ws = ws;
    this.nextId = 1;
    this.pending = new Map();
    ws.addEventListener("message", (ev) => dispatchCdpMessage(this.pending, ev.data));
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
const BASE_UTC = Date.UTC(2027, 3, 1, 8, 0, 0);

function evalScenario(cdp, sessionId, fnName) {
  return cdp.evalAsync(sessionId, `import('/harness/browserHarnessScenarios.mjs').then((m) => m.${fnName}(${BASE_UTC}))`);
}

const WAIT_LIMIT_MS = 15_000;

function delay(ms) {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

async function waitForValue(read, description) {
  const deadline = Date.now() + WAIT_LIMIT_MS;
  while (Date.now() < deadline) {
    const value = await read();
    if (value) return value;
    await delay(50);
  }
  throw new Error(`Timed out waiting for ${description}`);
}

async function readHarnessDocument(cdp, sessionId, expectedUrl) {
  try {
    const expression = `location.href === ${JSON.stringify(expectedUrl)} && document.readyState === 'complete' && window.__janakiHarnessDocument || null`;
    return await cdp.evalAsync(sessionId, expression);
  } catch (error) {
    if (/execution context was destroyed|cannot find context|inspected target navigated/i.test(error.message)) return null;
    throw error;
  }
}

function waitForHarnessDocument(cdp, sessionId, url, previousDocument = null) {
  return waitForValue(async () => {
    const marker = await readHarnessDocument(cdp, sessionId, url);
    return typeof marker === "string" && marker !== previousDocument ? marker : null;
  }, `loaded harness document at ${url}`);
}

async function openHarnessTab(cdp, url) {
  const targetId = (await cdp.send("Target.createTarget", { url: "about:blank" })).targetId;
  const sessionId = (await cdp.send("Target.attachToTarget", { targetId, flatten: true })).sessionId;
  await cdp.send("Page.enable", {}, sessionId);
  const navigation = await cdp.send("Page.navigate", { url }, sessionId);
  if (navigation.errorText) throw new Error(`Harness navigation failed: ${navigation.errorText}`);
  await waitForHarnessDocument(cdp, sessionId, url);
  return sessionId;
}

async function openTwoTabs(cdp, url) {
  const harnessUrl = `${url}/harness.html`;
  const sA = await openHarnessTab(cdp, harnessUrl);
  const sB = await openHarnessTab(cdp, harnessUrl);
  return { sA, sB };
}

async function reloadHarnessTab(cdp, sessionId) {
  const url = await cdp.evalAsync(sessionId, "location.href");
  const previousDocument = await waitForHarnessDocument(cdp, sessionId, url);
  await cdp.send("Page.reload", {}, sessionId);
  await waitForHarnessDocument(cdp, sessionId, url, previousDocument);
}

function waitForClearedSession(cdp, sessionId) {
  return waitForValue(() => cdp.evalAsync(sessionId, "window.__sessionB?.dek === null"), "tab B decrypted key clear");
}

async function verifyProvisionAndRotation(cdp, sA) {
  const p = await evalScenario(cdp, sA, "runProvisionScenario");
  assert.equal(p.missingCoordBlocked, true);
  assert.equal(p.enqOk, true);
  assert.equal(p.storedDeviceId, "Desk-PC-01");
  assert.equal(p.dupReason, "duplicate_operation_id");
  const r = await evalScenario(cdp, sA, "runRotationExpiryScenario");
  assert.equal(r.rotAt3hOk, true);
  assert.equal(r.rotAfter24hReason, "offline_window_expired");
  assert.equal(r.unlockAfter24hReason, "offline_window_expired");
  assert.equal(r.outboxCount, 1);
}

async function verifyRollbackAndIdleLock(cdp, sA, sB) {
  await reloadHarnessTab(cdp, sA);
  const rb = await evalScenario(cdp, sB, "runClockRollbackTabBScenario");
  assert.deepEqual(rb, { rolledBackReason: "clock_rollback_detected", withinTolOk: true, anchorNotRegressed: true, readName: "Synthetic Patient 1" });
  const idle = await evalScenario(cdp, sA, "runIdleLockAndMfaRecoveryScenario");
  const tabBKeyCleared = await waitForClearedSession(cdp, sB);
  assert.deepEqual(idle, { idleReason: "inactivity_timeout", rehydratedOk: true, decDeviceId: "Desk-PC-01", decOk: true });
  assert.equal(tabBKeyCleared, true);
}

async function verifyRollbackIdleMfaAndReceipts(cdp, sA, sB) {
  await verifyRollbackAndIdleLock(cdp, sA, sB);
  const rc = await evalScenario(cdp, sA, "runReceiptsAndCorruptAnchorScenario");
  assert.deepEqual(rc, { okStatus: "accepted", badReason: "invalid_signature", missingAnchorReason: "corrupt_auth_metadata" });
}

async function cleanupBrowserSession(cdp, browser, server) {
  try { await cdp.send("Browser.close"); } catch { /* ignore */ }
  cdp.close();
  browser.proc.kill();
  server.close();
  try { fs.rmSync(browser.userDataDir, { recursive: true, force: true, maxRetries: 5, retryDelay: 150 }); } catch { /* ignore */ }
}

test("Adversarial two-tab headless Chromium: lock coordinator, non-extending rotation, MFA recovery, global idle lock, clock rollback & ES256 receipts", { skip: !BROWSER_EXE }, async () => {
  const { server, url } = await startStaticServer(750);
  const browser = await launchBrowser(BROWSER_EXE);
  const cdp = await CdpClient.connect(browser.wsUrl);
  try {
    const { sA, sB } = await openTwoTabs(cdp, url);
    await verifyProvisionAndRotation(cdp, sA);
    await verifyRollbackIdleMfaAndReceipts(cdp, sA, sB);
  } finally {
    await cleanupBrowserSession(cdp, browser, server);
  }
});

async function verifyIndependentAnchorBoundary(cdp, sessionId) {
  const result = await evalScenario(cdp, sessionId, "runIndependentAnchorReview");
  console.log("Independent anchor review:", JSON.stringify(result));
  assert.deepEqual(result, { exactExpiry: "offline_window_expired", missingMfa: "invalid_server_auth_timestamp", missingDevice: "device_id_required" });
}

test("Independent review: exact expiry, missing server MFA and missing device fail closed", { skip: !BROWSER_EXE }, async () => {
  const { server, url } = await startStaticServer(750);
  const browser = await launchBrowser(BROWSER_EXE);
  const cdp = await CdpClient.connect(browser.wsUrl);
  try {
    const { sA } = await openTwoTabs(cdp, url);
    await verifyIndependentAnchorBoundary(cdp, sA);
  } finally {
    await cleanupBrowserSession(cdp, browser, server);
  }
});

async function verifyIndependentRetention(cdp, sessionId) {
  const { seeded, before, result, after } = await evalScenario(cdp, sessionId, "runIndependentRetentionReview");
  console.log("Independent retention review:", JSON.stringify({ seeded, before, result, after }));
  assert.equal(seeded, true);
  assert.deepEqual(before, { plaintextAbsent: true, encrypted: true, cacheCount: 2, outboxCount: 1 });
  assert.equal(result.expiredReadBlocked && result.expiredReadReason === "cached_record_expired", true);
  assert.deepEqual(result.sweep, { purgedReadCacheCount: 1, preservedUnsyncedOutboxCount: 1, hasExpiredUnsyncedOutbox: true, newOfflineWritesBlocked: true, bannerMessage: "Sync Required - Offline Window Expired" });
  assert.equal(result.recentReadOk && result.pendingRecovered, true);
  assert.equal(result.newWriteReason, "offline_window_expired_sync_required");
  assert.deepEqual(result.invalidWrites, ["cached_record_expired", "invalid_cache_timestamp", "invalid_cache_timestamp"]);
  assert.deepEqual(after, { plaintextAbsent: true, encrypted: true, cacheCount: 1, outboxCount: 1 });
}

test("Independent retention: expired cache cannot be read even before sweep; sealed pending data survives and blocks new writes", { skip: !BROWSER_EXE }, async () => {
  const { server, url } = await startStaticServer(750);
  const browser = await launchBrowser(BROWSER_EXE);
  const cdp = await CdpClient.connect(browser.wsUrl);
  try {
    const { sA } = await openTwoTabs(cdp, url);
    await verifyIndependentRetention(cdp, sA);
  } finally {
    await cleanupBrowserSession(cdp, browser, server);
  }
});

async function verifyFiveFailureLockout(cdp, sA, sB) {
  const seeded = await evalScenario(cdp, sA, "seedLockoutReview");
  assert.equal(seeded.queued, true);
  await reloadHarnessTab(cdp, sB);
  assert.deepEqual(await evalScenario(cdp, sB, "unlockLockoutTabB"), { recovered: true, version: "9007199254740993", device: "Review-Device" });
  const result = await evalScenario(cdp, sA, "runFiveFailureReview");
  assert.deepEqual(result, { attempts: [...Array(4).fill("invalid_local_credential"), "local_unlock_locked_out"], sixth: "local_unlock_locked_out", localUnlockErased: true, failures: 5, tabACleared: true });
  assert.equal(await waitForClearedSession(cdp, sB), true);
  await reloadHarnessTab(cdp, sA);
  await verifyLockedOutRecovery(cdp, sA, seeded.ciphertext);
}

async function verifyLockedOutRecovery(cdp, sessionId, ciphertext) {
  const result = await evalScenario(cdp, sessionId, "reviewLockedOutRecovery");
  const { ciphertext: storedCiphertext, ...metadata } = result;
  console.log("Five-failure recovery review:", JSON.stringify(metadata));
  assert.equal(storedCiphertext, ciphertext);
  assert.deepEqual(metadata, { rehydrated: "recovery_key_required", reprovision: "unsynced_outbox_exists_rekey_required", failures: 5, localUnlockErased: true, outboxCount: 1, plaintextAbsent: true });
}

test("Independent lockout: five failures clear both tabs, preserve ciphertext across reload and require controlled recovery", { skip: !BROWSER_EXE }, async () => {
  const { server, url } = await startStaticServer(750);
  const browser = await launchBrowser(BROWSER_EXE);
  const cdp = await CdpClient.connect(browser.wsUrl);
  try {
    const { sA, sB } = await openTwoTabs(cdp, url);
    await verifyFiveFailureLockout(cdp, sA, sB);
  } finally {
    await cleanupBrowserSession(cdp, browser, server);
  }
});

async function verifyOutboxTimestampReview(cdp, sessionId) {
  const result = await evalScenario(cdp, sessionId, "runOutboxTimestampReview");
  console.log("Outbox timestamp review:", JSON.stringify(result));
  assert.deepEqual(result.rejected, ["invalid_outbox_timestamp", "invalid_outbox_timestamp", "invalid_outbox_timestamp", "offline_window_expired_sync_required", "accepted", "accepted"]);
  assert.equal(result.seeded, true);
  const expected = { decryptDenied: true, blocked: true, banner: "Sync Required - Offline Data Integrity Check", writeReason: "outbox_integrity_check_required", originalPreserved: true };
  assert.deepEqual(result.future, expected);
  assert.deepEqual(result.invalid, expected);
  assert.equal(result.count, 1);
}

test("Independent outbox timestamp integrity: malformed creation times cannot evade write blocking or discard pending data", { skip: !BROWSER_EXE }, async () => {
  const { server, url } = await startStaticServer(750);
  const browser = await launchBrowser(BROWSER_EXE);
  const cdp = await CdpClient.connect(browser.wsUrl);
  try {
    const { sA } = await openTwoTabs(cdp, url);
    await verifyOutboxTimestampReview(cdp, sA);
  } finally {
    await cleanupBrowserSession(cdp, browser, server);
  }
});

async function verifyAccountSwitchIsolation(cdp, sA, sB) {
  const seeded = await evalScenario(cdp, sA, "seedAccountSwitchReview");
  assert.equal(seeded.seeded, true);
  assert.deepEqual(await evalScenario(cdp, sB, "prepareSuspendedAccountTab"), { unlocked: true, epoch: seeded.epoch });
  const result = await evalScenario(cdp, sA, "executeAccountSwitchReview");
  const resumed = await evalScenario(cdp, sB, "resumeSuspendedAccountTab");
  console.log("Account switch review:", JSON.stringify({ seeded, result, resumed }));
  assert.deepEqual(result, { secondDenied: "outbox_entry_not_accessible", secondEpoch: seeded.epoch + 1, restoredEpoch: seeded.epoch + 2, originalDenied: true, originalCleared: true, secondSessionDenied: true, freshRecovered: true, pendingCount: 1 });
  assert.deepEqual(resumed, { denied: true, cleared: true });
}

test("Independent account switch: A to B to A cannot revive stale sessions even if a tab misses notifications", { skip: !BROWSER_EXE }, async () => {
  const { server, url } = await startStaticServer(750);
  const browser = await launchBrowser(BROWSER_EXE);
  const cdp = await CdpClient.connect(browser.wsUrl);
  try {
    const { sA, sB } = await openTwoTabs(cdp, url);
    await verifyAccountSwitchIsolation(cdp, sA, sB);
  } finally {
    await cleanupBrowserSession(cdp, browser, server);
  }
});

async function prepareMetadataReset(cdp, sA) {
  const seeded = await evalScenario(cdp, sA, "seedAccountSwitchReview");
  assert.equal(seeded.seeded, true);
  const suspended = await evalScenario(cdp, sA, "prepareSuspendedAccountTab");
  assert.deepEqual(suspended, { unlocked: true, epoch: seeded.epoch });
  const oldGeneration = await cdp.evalAsync(sA, "window.__suspendedCoord.getObservedGeneration()");
  return { seeded, oldGeneration };
}

async function verifyMetadataResetIsolation(cdp, sA, sB) {
  const { seeded, oldGeneration } = await prepareMetadataReset(cdp, sA);
  const { generation, ...restored } = await evalScenario(cdp, sB, "recreateLockMetadata");
  const resumed = await evalScenario(cdp, sA, "resumeSuspendedAccountTab");
  assert.equal(typeof oldGeneration === "string" && typeof generation === "string" && oldGeneration !== generation, true);
  console.log("Lock metadata reset review:", JSON.stringify({ seeded, restored, resumed, generationChanged: oldGeneration !== generation }));
  assert.deepEqual(restored, { epoch: seeded.epoch, restored: true, recovered: true, pendingCount: 1 });
  assert.deepEqual(resumed, { denied: true, cleared: true });
}

test("Independent lock metadata reset: recreating the same numeric epoch never revives a detached old session", { skip: !BROWSER_EXE }, async () => {
  const { server, url } = await startStaticServer(750);
  const browser = await launchBrowser(BROWSER_EXE);
  const cdp = await CdpClient.connect(browser.wsUrl);
  try {
    const { sA, sB } = await openTwoTabs(cdp, url);
    await verifyMetadataResetIsolation(cdp, sA, sB);
  } finally {
    await cleanupBrowserSession(cdp, browser, server);
  }
});

function readReceiptFixture() {
  return JSON.parse(fs.readFileSync(path.join(HARNESS_ROOT, "receipt-wire-dotnet-fixture.json"), "utf8"));
}

async function verifyBrowserBridgeReceiptCases(cdp, sessionId) {
  const fixture = readReceiptFixture();
  const expression = `import('/js/offlineReceiptVerifier.js').then(async m => { const f = ${JSON.stringify(fixture)}; return Promise.all(f.cases.map(c => m.verifyBrowserReceipt(c.envelope, f.keyset, c.binding, f.nowUtcMs))); })`;
  const results = await cdp.evalAsync(sessionId, expression);
  assert.equal(results.length, fixture.cases.length);
  for (const [i, result] of results.entries()) {
    assert.equal(result.isValid, true);
    assert.equal(result.outcome, fixture.cases[i].outcome);
    assert.equal(result.serverRowVersion, fixture.cases[i].version);
    assert.equal(typeof result.syncReceiptId, "string");
  }
}

async function verifyBrowserBridgeReceiptNegatives(cdp, sessionId) {
  const fixture = readReceiptFixture();
  const expression = `import('/js/offlineReceiptVerifier.js').then(async m => { const f = ${JSON.stringify(fixture)}; const c = f.cases[0]; const bad = {...c.envelope, signature: 'A' + c.envelope.signature.slice(1)}; return Promise.all([m.verifyBrowserReceipt(bad,f.keyset,c.binding,f.nowUtcMs),m.verifyBrowserReceipt(c.envelope,f.keyset,{...c.binding,deviceId:'wrong'},f.nowUtcMs)]); })`;
  const results = await cdp.evalAsync(sessionId, expression);
  assert.deepEqual(results.map(r => [r.isValid, r.failureReason]), [[false, "invalid_signature"], [false, "device_id_mismatch"]]);
}

async function verifyBrowserBridgeLock(cdp, sA, sB) {
  const seeded = await evalScenario(cdp, sA, "seedLockoutReview");
  assert.equal(seeded.queued, true);
  const other = await evalScenario(cdp, sB, "unlockLockoutTabB");
  assert.equal(other.recovered, true);
  await cdp.evalAsync(sA, "import('/js/offlineLockCoordinator.js').then(m => m.broadcastBrowserLock())");
  assert.equal(await waitForClearedSession(cdp, sB), true);
  assert.equal(await waitForValue(() => cdp.evalAsync(sA, "window.__sessionA?.dek === null"), "initiating tab key clear"), true);
}

test("WP08 browser interop exports verify real .NET receipts without precision loss and globally lock both tabs", { skip: !BROWSER_EXE }, async () => {
  const { server, url } = await startStaticServer(750);
  const browser = await launchBrowser(BROWSER_EXE);
  const cdp = await CdpClient.connect(browser.wsUrl);
  try {
    const { sA, sB } = await openTwoTabs(cdp, url);
    await verifyBrowserBridgeReceiptCases(cdp, sA);
    await verifyBrowserBridgeReceiptNegatives(cdp, sA);
    await verifyBrowserBridgeLock(cdp, sA, sB);
  } finally {
    await cleanupBrowserSession(cdp, browser, server);
  }
});

async function verifyPartialKeyEviction(cdp, sessionId) {
  const seeded = await evalScenario(cdp, sessionId, "seedLockoutReview");
  assert.equal(seeded.queued, true);
  const evicted = await evalScenario(cdp, sessionId, "evictKeyPartitionReview");
  assert.deepEqual(evicted, { activeDenied: true, activeReason: "storage_evicted_or_missing", activeCleared: true, offlineReason: "storage_evicted_or_missing" });
  await reloadHarnessTab(cdp, sessionId);
  const { ciphertext, ...result } = await evalScenario(cdp, sessionId, "inspectEvictedPartitionRecovery");
  console.log("Partial key eviction review:", JSON.stringify(result));
  assert.equal(ciphertext, seeded.ciphertext);
  assert.deepEqual(result, { recoveryReason: "recovery_key_required", reprovision: "unsynced_outbox_exists_rekey_required", missingPartition: true, count: 1, pending: true });
}

test("Independent partial IndexedDB eviction: missing partition with sealed pending data requires controlled recovery after MFA", { skip: !BROWSER_EXE }, async () => {
  const { server, url } = await startStaticServer(750);
  const browser = await launchBrowser(BROWSER_EXE);
  const cdp = await CdpClient.connect(browser.wsUrl);
  try {
    const { sA } = await openTwoTabs(cdp, url);
    await verifyPartialKeyEviction(cdp, sA);
  } finally {
    await cleanupBrowserSession(cdp, browser, server);
  }
});

async function verifyPartitionIdentity(cdp, sessionId) {
  const result = await evalScenario(cdp, sessionId, "inspectPartitionIdentityReview");
  console.log("Stored partition identity review:", JSON.stringify(result));
  const denied = { reason: "corrupt_auth_metadata", unlocked: false };
  assert.deepEqual(result, { wrongAccount: denied, wrongRolePartition: denied, wrongDevice: { reason: "corrupt_auth_metadata", cleared: true }, restored: true });
}

test("Independent key partition metadata identity: altered account or role partition cannot authorize unlock", { skip: !BROWSER_EXE }, async () => {
  const { server, url } = await startStaticServer(750);
  const browser = await launchBrowser(BROWSER_EXE);
  const cdp = await CdpClient.connect(browser.wsUrl);
  try {
    const { sA } = await openTwoTabs(cdp, url);
    await verifyPartitionIdentity(cdp, sA);
  } finally {
    await cleanupBrowserSession(cdp, browser, server);
  }
});

async function verifyDurableCoreReceiptReview(cdp, sessionId) {
  const fixture = readReceiptFixture();
  const expression = `import('/harness/browserHarnessScenarios.mjs').then(m => m.inspectDurableCoreReceiptReview(${JSON.stringify(fixture)}))`;
  const result = await cdp.evalAsync(sessionId, expression);
  console.log("Durable sealed outbox review:", JSON.stringify(result));
  assert.deepEqual(result.transitions, { invalidRejected: true, pendingBefore: true, accepted: true, conflict: true, reviewed: true, persisted: [["accepted", false], ["conflict", true]] });
  assert.deepEqual(result.isolation, { locked: "session_locked", wrongDevice: "device_identity_mismatch", missingDevice: "device_id_required", otherCount: 0, foreign: "outbox_entry_not_accessible" });
}

test("Durable sealed outbox: signed transitions persist, reviewed conflicts remain conflicts, account and device isolation fail closed", { skip: !BROWSER_EXE }, async () => {
  const { server, url } = await startStaticServer(750);
  const browser = await launchBrowser(BROWSER_EXE);
  const cdp = await CdpClient.connect(browser.wsUrl);
  try {
    const { sA } = await openTwoTabs(cdp, url);
    await verifyDurableCoreReceiptReview(cdp, sA);
  } finally {
    await cleanupBrowserSession(cdp, browser, server);
  }
});
async function verifyAdapterBoundaryReview(cdp, sessionId) {
  const expression = "import('/harness/browserHarnessScenarios.mjs').then(m => m.inspectAdapterBoundaryReview())";
  const result = await cdp.evalAsync(sessionId, expression);
  console.log("WP08 adapter boundary review:", JSON.stringify(result));
  assert.deepEqual(result, { idleStillUnlocked: false, idlePendingCount: 0, raceCount: 0, finalUnlocked: false });
}

test("WP08 adapter status expiry and concurrent lock during list must expose no stale metadata", { skip: !BROWSER_EXE }, async () => {
  const { server, url } = await startStaticServer(750);
  const browser = await launchBrowser(BROWSER_EXE);
  const cdp = await CdpClient.connect(browser.wsUrl);
  try {
    const { sA } = await openTwoTabs(cdp, url);
    await verifyAdapterBoundaryReview(cdp, sA);
  } finally {
    await cleanupBrowserSession(cdp, browser, server);
  }
});

async function verifyPassiveStatusReview(cdp, sessionId) {
  const result = await evalScenario(cdp, sessionId, "inspectPassiveStatusReview");
  console.log("Passive offline status review:", JSON.stringify(result));
  assert.deepEqual(result, { listCount: 1, decrypted: true, checked: true, pendingCount: 1, activityUnchanged: true, expiryReason: "inactivity_timeout", unlockedAfterExpiry: false, keyCleared: true });
}

test("Passive offline status and list reads never extend inactivity and expose only owned entries", { skip: !BROWSER_EXE }, async () => {
  const { server, url } = await startStaticServer(750);
  const browser = await launchBrowser(BROWSER_EXE);
  const cdp = await CdpClient.connect(browser.wsUrl);
  try {
    const { sA } = await openTwoTabs(cdp, url);
    await verifyPassiveStatusReview(cdp, sA);
  } finally {
    await cleanupBrowserSession(cdp, browser, server);
  }
});

async function verifyColdStartOfflineReloadReview(cdp, sessionId) {
  const expression = "import('/harness/browserHarnessScenarios.mjs').then(m => m.inspectColdStartOfflineReloadReview())";
  const result = await cdp.evalAsync(sessionId, expression);
  console.log("Cold-start offline reload review:", JSON.stringify(result));
  assert.deepEqual(result, { bootOk: true, lockedReason: "session_locked", unlockOk: true, restoredAccount: "cold-start-account", restoredCount: 1 });
}

test("Cold-start offline reload fails closed while locked and restores scoped encrypted offline copy after local unlock", { skip: !BROWSER_EXE }, async () => {
  const { server, url } = await startStaticServer(750);
  const browser = await launchBrowser(BROWSER_EXE);
  const cdp = await CdpClient.connect(browser.wsUrl);
  try {
    const { sA } = await openTwoTabs(cdp, url);
    await verifyColdStartOfflineReloadReview(cdp, sA);
  } finally {
    await cleanupBrowserSession(cdp, browser, server);
  }
});

async function verifyColdStartNegativeRoleAndExpiryReview(cdp, sessionId) {
  const expression = "import('/harness/browserHarnessScenarios.mjs').then(m => m.inspectColdStartNegativeRoleAndExpiryReview())";
  const result = await cdp.evalAsync(sessionId, expression);
  console.log("Cold-start negative role/expiry review:", JSON.stringify(result));
  assert.deepEqual(result.emptyRole, { ok: false, reason: "invalid_offline_roles", roles: [], unlocked: false, lockState: "locked" });
  assert.deepEqual(result.unknownRole, { ok: false, reason: "invalid_offline_roles", roles: [], unlocked: false, lockState: "locked" });
  assert.deepEqual(result.expired, { ok: false, reason: "offline_window_expired", roles: [], unlocked: false, lockState: "locked" });
  assert.deepEqual(result.dentist, { ok: true, reason: "ok", roles: ["Dentist"], unlocked: true, lockState: "unlocked" });
}

test("Cold-start offline unlock rejects empty/unknown roles and expired window while preserving verified Dentist role", { skip: !BROWSER_EXE }, async () => {
  const { server, url } = await startStaticServer(750);
  const browser = await launchBrowser(BROWSER_EXE);
  const cdp = await CdpClient.connect(browser.wsUrl);
  try {
    const { sA } = await openTwoTabs(cdp, url);
    await verifyColdStartNegativeRoleAndExpiryReview(cdp, sA);
  } finally {
    await cleanupBrowserSession(cdp, browser, server);
  }
});

async function verifyE06RecoveryBoundaryReview(cdp, sessionId) {
  const expression = "import('/harness/browserHarnessScenarios.mjs').then(m => m.inspectE06RecoveryBoundaryReview())";
  const result = await cdp.evalAsync(sessionId, expression);
  console.log("E06 recovery boundary review:", JSON.stringify(result));
  assert.deepEqual(result, { coldReason: "storage_evicted_or_missing", rebootReason: "recovery_key_required", sealedCount: 1, plaintextAbsent: true });
}

test("E06 evicted partition fails closed on cold-start and rehydrate without discarding sealed outbox", { skip: !BROWSER_EXE }, async () => {
  const { server, url } = await startStaticServer(750);
  const browser = await launchBrowser(BROWSER_EXE);
  const cdp = await CdpClient.connect(browser.wsUrl);
  try {
    const { sA } = await openTwoTabs(cdp, url);
    await verifyE06RecoveryBoundaryReview(cdp, sA);
  } finally {
    await cleanupBrowserSession(cdp, browser, server);
  }
});
async function verifyAdapterCacheIdentityReview(cdp, sessionId) {
  const result = await evalScenario(cdp, sessionId, "inspectAdapterCacheIdentityReview");
  console.log("WP08 adapter cache identity review:", JSON.stringify(result));
  assert.deepEqual(result, { valid: { write: true, visible: "owned" }, foreign: { write: false, visible: "owned" }, device: { write: false, visible: "owned" } });
}

test("WP08 cache hydration must reject foreign account and device payloads", { skip: !BROWSER_EXE }, async () => {
  const { server, url } = await startStaticServer(750);
  const browser = await launchBrowser(BROWSER_EXE);
  const cdp = await CdpClient.connect(browser.wsUrl);
  try {
    const { sA } = await openTwoTabs(cdp, url);
    await verifyAdapterCacheIdentityReview(cdp, sA);
  } finally {
    await cleanupBrowserSession(cdp, browser, server);
  }
});

async function verifyAdapterLegacyCacheIdentity(cdp, sessionId) {
  const result = await evalScenario(cdp, sessionId, "inspectAdapterLegacyCacheIdentity");
  console.log("WP08 legacy cache identity review:", JSON.stringify(result));
  assert.deepEqual(result, { invalid: "cache_identity_mismatch", bootstrap: true, read: "cache_identity_mismatch", exposed: false, unlocked: false });
}

test("WP08 rejects foreign bootstrap payload and fails closed on legacy misbound cache", { skip: !BROWSER_EXE }, async () => {
  const { server, url } = await startStaticServer(750);
  const browser = await launchBrowser(BROWSER_EXE);
  const cdp = await CdpClient.connect(browser.wsUrl);
  try {
    const { sA } = await openTwoTabs(cdp, url);
    await verifyAdapterLegacyCacheIdentity(cdp, sA);
  } finally {
    await cleanupBrowserSession(cdp, browser, server);
  }
});
