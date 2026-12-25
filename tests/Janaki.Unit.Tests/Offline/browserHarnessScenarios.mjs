// Browser-executed WP06 adversarial scenario helpers (SS-STD-001 v1.0, <= 10 lines/fn).
import * as store from "/js/offlineEncryptedStore.js";
import * as lock from "/js/offlineLockCoordinator.js";
import * as verifier from "/js/offlineReceiptVerifier.js";

function readAllStore(db, storeName) {
  return new Promise((resolve) => {
    const req = db.transaction(storeName, "readonly").objectStore(storeName).getAll();
    req.onsuccess = () => resolve(req.result);
  });
}

function readKeyStore(db, key) {
  return new Promise((resolve) => {
    const req = db.transaction("key_partitions", "readonly").objectStore("key_partitions").get(key);
    req.onsuccess = () => resolve(req.result);
  });
}

async function checkMissingCoordBlocked(db, baseUtc) {
  try {
    await store.provisionPartition(db, window, {
      accountId: "acc-rec-1", deviceId: "Desk-PC-01", roles: ["Receptionist"],
      partition: store.PARTITION_RECEPTION, passphrase: "SynthPin#2026",
      serverLastOnlineAuthUtcMs: baseUtc, nowUtcMs: baseUtc
    });
    return false;
  } catch (e) {
    return e.message === "lock_coordinator_required";
  }
}

async function provisionTabA(db, baseUtc) {
  window.__coordA = lock.createCrossTabLockCoordinator(window, "tab-a", () => window.__sessionA?.clear());
  await store.provisionPartition(db, window, {
    accountId: "acc-rec-1", deviceId: "Desk-PC-01", roles: ["Receptionist"],
    partition: store.PARTITION_RECEPTION, passphrase: "SynthPin#2026",
    serverLastOnlineAuthUtcMs: baseUtc, nowUtcMs: baseUtc, lockCoordinator: window.__coordA
  });
}

async function provisionAndUnlockAt3h(db, baseUtc, t3h) {
  await provisionTabA(db, baseUtc);
  const u = await store.unlockPartition(db, window, {
    accountId: "acc-rec-1", roles: ["Receptionist"], partition: store.PARTITION_RECEPTION,
    passphrase: "SynthPin#2026", nowUtcMs: t3h, lockCoordinator: window.__coordA
  });
  window.__sessionA = u.session;
}

export async function runProvisionScenario(baseUtc) {
  const db = await store.openOfflineDatabase(indexedDB);
  const t3h = baseUtc + 3 * 3600000;
  const missingCoordBlocked = await checkMissingCoordBlocked(db, baseUtc);
  await provisionAndUnlockAt3h(db, baseUtc, t3h);
  await store.putEncryptedCacheEntry(db, window, window.__sessionA, { entryId: "rec-1", cachedUtcMs: baseUtc, payload: { fullName: "Synthetic Patient 1" }, nowUtcMs: t3h });
  const enq = await store.enqueueEncryptedOutbox(db, window, window.__sessionA, { operationId: "22222222-2222-2222-2222-222222222222", expectedRowVersion: 1, createdUtcMs: baseUtc, payload: { action: "book" }, nowUtcMs: t3h });
  const dup = await store.enqueueEncryptedOutbox(db, window, window.__sessionA, { operationId: "22222222-2222-2222-2222-222222222222", expectedRowVersion: 2, createdUtcMs: baseUtc, payload: { action: "dup" }, nowUtcMs: t3h });
  return { missingCoordBlocked, enqOk: enq.ok, storedDeviceId: enq.record?.deviceId, dupReason: dup.reason };
}

export async function runRotationExpiryScenario(baseUtc) {
  const db = await store.openOfflineDatabase(indexedDB);
  const t3h = baseUtc + 3 * 3600000 + 1000;
  const t24h = baseUtc + 24 * 3600000 + 1000;
  const rotAt3h = await store.rotatePartitionPassphrase(db, window, { accountId: "acc-rec-1", roles: ["Receptionist"], partition: store.PARTITION_RECEPTION, currentPassphrase: "SynthPin#2026", newPassphrase: "RotatedPin#2026", nowUtcMs: t3h, lockCoordinator: window.__coordA });
  const rotAfter24h = await store.rotatePartitionPassphrase(db, window, { accountId: "acc-rec-1", roles: ["Receptionist"], partition: store.PARTITION_RECEPTION, currentPassphrase: "RotatedPin#2026", newPassphrase: "BypassPin#2026", nowUtcMs: t24h, lockCoordinator: window.__coordA });
  const unlockAfter24h = await store.unlockPartition(db, window, { accountId: "acc-rec-1", roles: ["Receptionist"], partition: store.PARTITION_RECEPTION, passphrase: "RotatedPin#2026", nowUtcMs: t24h, lockCoordinator: window.__coordA });
  const outboxCount = (await readAllStore(db, "sealed_outbox")).length;
  return { rotAt3hOk: rotAt3h.rotated, rotAfter24hReason: rotAfter24h.reason, unlockAfter24hReason: unlockAfter24h.reason, outboxCount };
}

export async function runClockRollbackTabBScenario(baseUtc) {
  const db = await store.openOfflineDatabase(indexedDB);
  window.__coordB = lock.createCrossTabLockCoordinator(window, "tab-b", () => window.__sessionB?.clear());
  const rolledBack = await store.unlockPartition(db, window, { accountId: "acc-rec-1", roles: ["Receptionist"], partition: store.PARTITION_RECEPTION, passphrase: "RotatedPin#2026", nowUtcMs: baseUtc + 3 * 3600000 - 6 * 60000, lockCoordinator: window.__coordB });
  const withinTol = await store.unlockPartition(db, window, { accountId: "acc-rec-1", roles: ["Receptionist"], partition: store.PARTITION_RECEPTION, passphrase: "RotatedPin#2026", nowUtcMs: baseUtc + 3 * 3600000 - 2 * 60000, lockCoordinator: window.__coordB });
  window.__sessionB = withinTol.session;
  const anchor = (await readKeyStore(db, store.CLOCK_ANCHOR_KEY)).lastObservedUtcMs;
  const readOk = await store.getDecryptedCacheEntry(db, window, window.__sessionB, { entryId: "rec-1", nowUtcMs: baseUtc + 3 * 3600000 + 2000 });
  return { rolledBackReason: rolledBack.reason, withinTolOk: withinTol.unlocked, anchorNotRegressed: anchor >= baseUtc + 3 * 3600000 + 1000, readName: readOk.payload?.fullName };
}

export async function runIdleLockAndMfaRecoveryScenario(baseUtc) {
  const db = await store.openOfflineDatabase(indexedDB);
  const coord = lock.createCrossTabLockCoordinator(window, "tab-a-idle", () => {});
  const t0 = baseUtc + 3 * 3600000 + 3000;
  const u = await store.unlockPartition(db, window, { accountId: "acc-rec-1", roles: ["Receptionist"], partition: store.PARTITION_RECEPTION, passphrase: "RotatedPin#2026", nowUtcMs: t0, lockCoordinator: coord });
  const idleErr = await store.getDecryptedCacheEntry(db, window, u.session, { entryId: "rec-1", nowUtcMs: t0 + 11 * 60000 });
  const t25h = baseUtc + 25 * 3600000;
  const rehydrated = await store.rehydrateOnlineAuth(db, window, { accountId: "acc-rec-1", deviceId: "Desk-PC-01", roles: ["Receptionist"], partition: store.PARTITION_RECEPTION, passphrase: "RotatedPin#2026", serverLastOnlineAuthUtcMs: t25h, nowUtcMs: t25h, lockCoordinator: coord });
  const dec = await store.decryptOutboxEntry(db, window, rehydrated.session, { operationId: "22222222-2222-2222-2222-222222222222", nowUtcMs: t25h + 1000 });
  coord.dispose();
  return { idleReason: idleErr.reason, rehydratedOk: rehydrated.unlocked, decDeviceId: dec.deviceId, decOk: dec.ok };
}

function toB64u(bytes) {
  return btoa(String.fromCharCode(...bytes)).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/g, "");
}

async function buildSignedChromeReceipt() {
  const pair = await crypto.subtle.generateKey({ name: "ECDSA", namedCurve: "P-256" }, true, ["sign", "verify"]);
  const jwk = await crypto.subtle.exportKey("jwk", pair.publicKey);
  const payload = { actor_account_id: "11111111-1111-1111-1111-111111111111", device_id: "Desk-01", key_id: "k1", occurred_utc: "2027-03-10T08:15:30.123456Z", operation_id: "22222222-2222-2222-2222-222222222222", outcome: "accepted", server_row_version: "42", sync_receipt_id: "33333333-3333-3333-3333-333333333333" };
  const bytes = new TextEncoder().encode(JSON.stringify(payload));
  const sig = new Uint8Array(await crypto.subtle.sign({ name: "ECDSA", hash: "SHA-256" }, pair.privateKey, bytes));
  const keyset = [{ key_id: "k1", public_jwk: { kty: jwk.kty, crv: jwk.crv, x: jwk.x, y: jwk.y }, not_before_utc: "2027-03-01T00:00:00+00:00", expires_utc: "2027-04-01T00:00:00+00:00" }];
  return { payload, bytes, sig, keyset };
}

async function runReceiptChecksInChrome() {
  const { payload, bytes, sig, keyset } = await buildSignedChromeReceipt();
  const binding = { operationId: payload.operation_id, actorAccountId: payload.actor_account_id, deviceId: payload.device_id };
  const outbox = { operationId: payload.operation_id, authorAccountId: payload.actor_account_id, deviceId: payload.device_id, status: "pending" };
  const now = Date.parse("2027-03-10T08:16:00.000Z");
  const okRes = await verifier.applyReceiptToOutboxEntry(crypto.subtle, outbox, { payload: toB64u(bytes), signature: toB64u(sig) }, keyset, binding, now);
  sig[0] ^= 0xff;
  const badRes = await verifier.applyReceiptToOutboxEntry(crypto.subtle, outbox, { payload: toB64u(bytes), signature: toB64u(sig) }, keyset, binding, now);
  return { okStatus: okRes.outboxEntry.status, badReason: badRes.reason };
}

function deleteClockAnchor(db) {
  return new Promise((resolve) => {
    const tx = db.transaction("key_partitions", "readwrite");
    tx.objectStore("key_partitions").delete(store.CLOCK_ANCHOR_KEY);
    tx.oncomplete = () => resolve();
  });
}

export async function runReceiptsAndCorruptAnchorScenario(baseUtc) {
  const receiptRes = await runReceiptChecksInChrome();
  const db = await store.openOfflineDatabase(indexedDB);
  await deleteClockAnchor(db);
  const coord = lock.createCrossTabLockCoordinator(window, "tab-a-anchor", () => {});
  const missingAnchor = await store.unlockPartition(db, window, { accountId: "acc-rec-1", roles: ["Receptionist"], partition: store.PARTITION_RECEPTION, passphrase: "RotatedPin#2026", nowUtcMs: baseUtc + 26 * 3600000, lockCoordinator: coord });
  coord.dispose();
  return { ...receiptRes, missingAnchorReason: missingAnchor.reason };
}

function reviewOptions(baseUtc, coordinator, accountId) {
  return { accountId, deviceId: "Review-Device", roles: ["Receptionist"], partition: store.PARTITION_RECEPTION,
    passphrase: "SyntheticReview#1", serverLastOnlineAuthUtcMs: baseUtc, nowUtcMs: baseUtc, lockCoordinator: coordinator };
}

async function callReviewOperation(operation) {
  try { const result = await operation(); return result.reason ?? "accepted"; }
  catch (error) { return error.message; }
}

export async function runIndependentAnchorReview(baseUtc) {
  const db = await store.openOfflineDatabase(indexedDB);
  const coord = lock.createCrossTabLockCoordinator(window, "independent-review", () => {});
  const opts = reviewOptions(baseUtc, coord, "review-anchor");
  await store.provisionPartition(db, window, opts);
  const expiry = await store.unlockPartition(db, window, { ...opts, nowUtcMs: baseUtc + 86400000 });
  const missingMfa = await callReviewOperation(() => store.rehydrateOnlineAuth(db, window, { ...opts, serverLastOnlineAuthUtcMs: undefined, nowUtcMs: baseUtc + 90000000 }));
  const missingDevice = await callReviewOperation(() => store.provisionPartition(db, window, { ...opts, accountId: "review-device", deviceId: undefined, nowUtcMs: baseUtc + 90000000, serverLastOnlineAuthUtcMs: baseUtc + 90000000 }));
  coord.dispose();
  return { exactExpiry: expiry.reason, missingMfa, missingDevice };
}

const DAY_MS = 86400000;
const RETENTION_OPERATION_ID = "55555555-5555-5555-5555-555555555555";
const RETENTION_SENTINEL = "Synthetic retention patient sentinel";

async function seedRetentionData(db, opts, baseUtc) {
  const session = await store.provisionPartition(db, window, opts);
  const cached = await store.putEncryptedCacheEntry(db, window, session, { entryId: "retention-old", cachedUtcMs: baseUtc, nowUtcMs: baseUtc, payload: { name: RETENTION_SENTINEL } });
  const queued = await store.enqueueEncryptedOutbox(db, window, session, { operationId: RETENTION_OPERATION_ID, expectedRowVersion: 1, createdUtcMs: baseUtc, nowUtcMs: baseUtc, payload: { name: RETENTION_SENTINEL } });
  const freshUtc = baseUtc + 3600000;
  const fresh = await store.unlockPartition(db, window, { ...opts, nowUtcMs: freshUtc });
  const recent = await store.putEncryptedCacheEntry(db, window, fresh.session, { entryId: "retention-fresh", cachedUtcMs: freshUtc, nowUtcMs: freshUtc, payload: { name: RETENTION_SENTINEL } });
  return cached.ok && queued.ok && recent.ok;
}

async function inspectRetentionStorage(db) {
  const cache = await readAllStore(db, "read_cache");
  const outbox = await readAllStore(db, "sealed_outbox");
  return { plaintextAbsent: !JSON.stringify({ cache, outbox }).includes(RETENTION_SENTINEL), encrypted: [...cache, ...outbox].every((r) => Boolean(r.ciphertextB64 && r.ivB64)), cacheCount: cache.length, outboxCount: outbox.length };
}

async function probeInvalidCacheWrites(db, session, nowUtcMs) {
  const old = await store.putEncryptedCacheEntry(db, window, session, { entryId: "retention-reinsert", cachedUtcMs: nowUtcMs - 7 * DAY_MS - 1, nowUtcMs, payload: {} });
  const future = await store.putEncryptedCacheEntry(db, window, session, { entryId: "retention-future", cachedUtcMs: nowUtcMs + 6 * 60000, nowUtcMs, payload: {} });
  const invalid = await store.putEncryptedCacheEntry(db, window, session, { entryId: "retention-invalid", cachedUtcMs: NaN, nowUtcMs, payload: {} });
  return [old.reason, future.reason, invalid.reason];
}

async function checkRetentionAfterReauth(db, opts, nowUtcMs) {
  const reauth = await store.rehydrateOnlineAuth(db, window, { ...opts, serverLastOnlineAuthUtcMs: nowUtcMs, nowUtcMs });
  const expiredRead = await store.getDecryptedCacheEntry(db, window, reauth.session, { entryId: "retention-old", nowUtcMs });
  const sweep = await store.runRetentionSweep(db, window, nowUtcMs);
  const recentRead = await store.getDecryptedCacheEntry(db, window, reauth.session, { entryId: "retention-fresh", nowUtcMs });
  const pending = await store.decryptOutboxEntry(db, window, reauth.session, { operationId: RETENTION_OPERATION_ID, nowUtcMs });
  const next = await store.enqueueEncryptedOutbox(db, window, reauth.session, { operationId: "66666666-6666-6666-6666-666666666666", expectedRowVersion: 1, createdUtcMs: nowUtcMs, nowUtcMs, payload: {} });
  const invalidWrites = await probeInvalidCacheWrites(db, reauth.session, nowUtcMs);
  return { expiredReadBlocked: !expiredRead.ok, expiredReadReason: expiredRead.reason ?? "plaintext_returned", sweep, recentReadOk: recentRead.ok, pendingRecovered: pending.ok && pending.status === "pending" && pending.payload?.name === RETENTION_SENTINEL && pending.deviceId === opts.deviceId, newWriteReason: next.reason, invalidWrites };
}

export async function runIndependentRetentionReview(baseUtc) {
  const db = await store.openOfflineDatabase(indexedDB);
  const coord = lock.createCrossTabLockCoordinator(window, "independent-retention-review", () => {});
  const opts = reviewOptions(baseUtc, coord, "review-retention");
  const seeded = await seedRetentionData(db, opts, baseUtc);
  const before = await inspectRetentionStorage(db);
  const result = await checkRetentionAfterReauth(db, opts, baseUtc + 7 * DAY_MS + 1);
  const after = await inspectRetentionStorage(db);
  coord.dispose();
  return { seeded, before, result, after };
}

const LOCKOUT_OPERATION_ID = "77777777-7777-7777-7777-777777777777";
const LOCKOUT_ACCOUNT = "review-lockout";
const LOCKOUT_SENTINEL = "Synthetic lockout appointment sentinel";

export async function seedLockoutReview(baseUtc) {
  const db = await store.openOfflineDatabase(indexedDB);
  window.__coordA = lock.createCrossTabLockCoordinator(window, "lockout-a", () => window.__sessionA?.clear());
  const opts = reviewOptions(baseUtc, window.__coordA, LOCKOUT_ACCOUNT);
  window.__sessionA = await store.provisionPartition(db, window, opts);
  const queued = await store.enqueueEncryptedOutbox(db, window, window.__sessionA, { operationId: LOCKOUT_OPERATION_ID, expectedRowVersion: "9007199254740993", createdUtcMs: baseUtc, nowUtcMs: baseUtc, payload: { name: LOCKOUT_SENTINEL } });
  return { queued: queued.ok, ciphertext: queued.record?.ciphertextB64 };
}

export async function unlockLockoutTabB(baseUtc) {
  const db = await store.openOfflineDatabase(indexedDB);
  window.__coordB = lock.createCrossTabLockCoordinator(window, "lockout-b", () => window.__sessionB?.clear());
  const opts = reviewOptions(baseUtc, window.__coordB, LOCKOUT_ACCOUNT);
  const result = await store.unlockPartition(db, window, opts);
  window.__sessionB = result.session;
  const pending = await store.decryptOutboxEntry(db, window, result.session, { operationId: LOCKOUT_OPERATION_ID, nowUtcMs: baseUtc });
  return { recovered: pending.ok && pending.payload?.name === LOCKOUT_SENTINEL, version: pending.expectedRowVersion, device: pending.deviceId };
}

async function failFiveUnlocks(db, opts) {
  const reasons = [];
  for (let i = 1; i <= 5; i++) {
    const result = await store.unlockPartition(db, window, { ...opts, nowUtcMs: opts.nowUtcMs + i, passphrase: "SyntheticWrongPin" });
    reasons.push(result.reason);
  }
  return reasons;
}

function isLocalUnlockErased(record) {
  return record.wrappedKeyB64 === null && !record.hasWrappedCredential;
}

export async function runFiveFailureReview(baseUtc) {
  const db = await store.openOfflineDatabase(indexedDB);
  const opts = reviewOptions(baseUtc, window.__coordA, LOCKOUT_ACCOUNT);
  const attempts = await failFiveUnlocks(db, opts);
  const sixth = await store.unlockPartition(db, window, { ...opts, nowUtcMs: baseUtc + 6 });
  const key = await readKeyStore(db, `${LOCKOUT_ACCOUNT}:${store.PARTITION_RECEPTION}`);
  return { attempts, sixth: sixth.reason, localUnlockErased: isLocalUnlockErased(key), failures: key.failedUnlockCount, tabACleared: window.__sessionA.dek === null };
}

export async function reviewLockedOutRecovery(baseUtc) {
  const db = await store.openOfflineDatabase(indexedDB);
  const nowUtcMs = baseUtc + 1000;
  const coord = lock.createCrossTabLockCoordinator(window, "lockout-recovery", () => {});
  const opts = reviewOptions(nowUtcMs, coord, LOCKOUT_ACCOUNT);
  const rehydrated = await store.rehydrateOnlineAuth(db, window, opts);
  const reprovision = await callReviewOperation(() => store.provisionPartition(db, window, opts));
  const key = await readKeyStore(db, `${LOCKOUT_ACCOUNT}:${store.PARTITION_RECEPTION}`);
  const outbox = await readAllStore(db, "sealed_outbox");
  coord.dispose();
  return { rehydrated: rehydrated.reason, reprovision, failures: key.failedUnlockCount, localUnlockErased: isLocalUnlockErased(key), outboxCount: outbox.length, ciphertext: outbox[0]?.ciphertextB64, plaintextAbsent: !JSON.stringify(outbox).includes(LOCKOUT_SENTINEL) };
}

const TIMESTAMP_OPERATION = "88888888-8888-8888-8888-888888888888";
const TIMESTAMP_NEXT = "99999999-9999-9999-9999-999999999999";

function queueAt(db, session, operationId, createdUtcMs, nowUtcMs) {
  return store.enqueueEncryptedOutbox(db, window, session, { operationId, expectedRowVersion: "1", createdUtcMs, nowUtcMs, payload: { name: "Synthetic timestamp review" } });
}

function removeSyntheticOutboxProbe(db) {
  return new Promise((resolve, reject) => {
    const tx = db.transaction("sealed_outbox", "readwrite");
    tx.objectStore("sealed_outbox").delete(TIMESTAMP_NEXT);
    tx.oncomplete = () => resolve();
    tx.onabort = () => reject(tx.error);
  });
}

async function checkNewTimestampBoundaries(db, session, nowUtcMs) {
  const reasons = [];
  for (const createdUtcMs of [NaN, -1, nowUtcMs + 6 * 60000, nowUtcMs - 7 * DAY_MS - 1, nowUtcMs - 7 * DAY_MS, nowUtcMs + 2 * 60000]) {
    const result = await queueAt(db, session, TIMESTAMP_NEXT, createdUtcMs, nowUtcMs);
    reasons.push(result.reason ?? "accepted");
    if (result.ok) await removeSyntheticOutboxProbe(db);
  }
  return reasons;
}

function replaceOutboxTimestamp(db, record, createdUtcMs) {
  return new Promise((resolve, reject) => {
    const tx = db.transaction("sealed_outbox", "readwrite");
    tx.objectStore("sealed_outbox").put({ ...record, createdUtcMs });
    tx.oncomplete = () => resolve();
    tx.onabort = () => reject(tx.error);
  });
}

async function probeCorruptTimestamp(db, session, original, createdUtcMs, nowUtcMs) {
  await replaceOutboxTimestamp(db, original, createdUtcMs);
  const dec = await store.decryptOutboxEntry(db, window, session, { operationId: original.operationId, nowUtcMs });
  const summary = await store.runRetentionSweep(db, window, nowUtcMs);
  const write = await queueAt(db, session, TIMESTAMP_NEXT, nowUtcMs, nowUtcMs);
  if (write.ok) await removeSyntheticOutboxProbe(db);
  const pending = (await readAllStore(db, "sealed_outbox")).find((r) => r.operationId === original.operationId);
  return { decryptDenied: !dec.ok, blocked: summary.newOfflineWritesBlocked, banner: summary.bannerMessage, writeReason: write.reason ?? "accepted", originalPreserved: pending?.ciphertextB64 === original.ciphertextB64 && pending?.status === "pending" };
}

export async function runOutboxTimestampReview(baseUtc) {
  const db = await store.openOfflineDatabase(indexedDB);
  const coord = lock.createCrossTabLockCoordinator(window, "timestamp-review", () => {});
  const session = await store.provisionPartition(db, window, reviewOptions(baseUtc, coord, "timestamp-review"));
  const rejected = await checkNewTimestampBoundaries(db, session, baseUtc);
  const seeded = await queueAt(db, session, TIMESTAMP_OPERATION, baseUtc, baseUtc);
  const future = await probeCorruptTimestamp(db, session, seeded.record, baseUtc + 6 * 60000, baseUtc);
  const invalid = await probeCorruptTimestamp(db, session, seeded.record, NaN, baseUtc);
  coord.dispose();
  return { rejected, seeded: seeded.ok, future, invalid, count: (await readAllStore(db, "sealed_outbox")).length };
}

const SWITCH_FIRST = "account-switch-first";
const SWITCH_SECOND = "account-switch-second";
const SWITCH_OPERATION = "aaaaaaaa-1111-4111-8111-aaaaaaaaaaaa";

export async function seedAccountSwitchReview(baseUtc) {
  const db = await store.openOfflineDatabase(indexedDB);
  window.__switchCoord = lock.createCrossTabLockCoordinator(window, "switch-a", () => {});
  window.__originalSwitchSession = await store.provisionPartition(db, window, reviewOptions(baseUtc, window.__switchCoord, SWITCH_FIRST));
  const queued = await queueAt(db, window.__originalSwitchSession, SWITCH_OPERATION, baseUtc, baseUtc);
  return { seeded: queued.ok, epoch: window.__switchCoord.getObservedEpoch() };
}

export async function prepareSuspendedAccountTab(baseUtc) {
  const db = await store.openOfflineDatabase(indexedDB);
  window.__suspendedCoord = lock.createCrossTabLockCoordinator(window, "switch-b", () => window.__suspendedSession?.clear());
  const result = await store.unlockPartition(db, window, reviewOptions(baseUtc, window.__suspendedCoord, SWITCH_FIRST));
  window.__suspendedSession = result.session;
  window.__suspendedCoord.dispose(); // Model a tab missing storage and broadcast notifications.
  return { unlocked: result.unlocked, epoch: window.__suspendedCoord.getObservedEpoch() };
}

async function decryptSwitchOperation(db, session, nowUtcMs) {
  return store.decryptOutboxEntry(db, window, session, { operationId: SWITCH_OPERATION, nowUtcMs });
}

async function switchToSecondAccount(db, baseUtc) {
  const second = await store.provisionPartition(db, window, reviewOptions(baseUtc, window.__switchCoord, SWITCH_SECOND));
  const denied = await decryptSwitchOperation(db, second, baseUtc);
  return { second, denied: denied.reason, epoch: window.__switchCoord.getObservedEpoch() };
}

export async function executeAccountSwitchReview(baseUtc) {
  const db = await store.openOfflineDatabase(indexedDB);
  const other = await switchToSecondAccount(db, baseUtc);
  const restored = await store.unlockPartition(db, window, reviewOptions(baseUtc, window.__switchCoord, SWITCH_FIRST));
  const stale = await decryptSwitchOperation(db, window.__originalSwitchSession, baseUtc);
  const cross = await decryptSwitchOperation(db, other.second, baseUtc);
  const fresh = await decryptSwitchOperation(db, restored.session, baseUtc);
  return { secondDenied: other.denied, secondEpoch: other.epoch, restoredEpoch: window.__switchCoord.getObservedEpoch(), originalDenied: !stale.ok, originalCleared: window.__originalSwitchSession.dek === null, secondSessionDenied: !cross.ok, freshRecovered: fresh.ok, pendingCount: (await readAllStore(db, "sealed_outbox")).length };
}

export async function resumeSuspendedAccountTab(baseUtc) {
  const db = await store.openOfflineDatabase(indexedDB);
  const result = await decryptSwitchOperation(db, window.__suspendedSession, baseUtc);
  return { denied: !result.ok, cleared: window.__suspendedSession.dek === null };
}

export async function recreateLockMetadata(baseUtc) {
  const db = await store.openOfflineDatabase(indexedDB);
  window.localStorage.clear(); // Only this disposable synthetic harness origin.
  const coord = lock.createCrossTabLockCoordinator(window, "reset-fresh", () => {});
  const restored = await store.unlockPartition(db, window, reviewOptions(baseUtc, coord, SWITCH_FIRST));
  const read = await decryptSwitchOperation(db, restored.session, baseUtc);
  return { epoch: coord.getObservedEpoch(), generation: coord.getObservedGeneration(), restored: restored.unlocked, recovered: read.ok, pendingCount: (await readAllStore(db, "sealed_outbox")).length };
}

function deleteSyntheticPartition(db, accountId) {
  return new Promise((resolve, reject) => {
    const tx = db.transaction("key_partitions", "readwrite");
    tx.objectStore("key_partitions").delete(`${accountId}:${store.PARTITION_RECEPTION}`);
    tx.oncomplete = () => resolve();
    tx.onabort = () => reject(tx.error);
  });
}

export async function evictKeyPartitionReview(baseUtc) {
  const db = await store.openOfflineDatabase(indexedDB);
  await deleteSyntheticPartition(db, LOCKOUT_ACCOUNT);
  const current = await store.decryptOutboxEntry(db, window, window.__sessionA, { operationId: LOCKOUT_OPERATION_ID, nowUtcMs: baseUtc });
  const opts = reviewOptions(baseUtc, window.__coordA, LOCKOUT_ACCOUNT);
  const offline = await store.unlockPartition(db, window, opts);
  return { activeDenied: !current.ok, activeReason: current.reason, activeCleared: window.__sessionA.dek === null, offlineReason: offline.reason };
}

export async function inspectEvictedPartitionRecovery(baseUtc) {
  const db = await store.openOfflineDatabase(indexedDB);
  const coord = lock.createCrossTabLockCoordinator(window, "eviction-recovery", () => {});
  const opts = reviewOptions(baseUtc + 1000, coord, LOCKOUT_ACCOUNT);
  const rehydrated = await store.rehydrateOnlineAuth(db, window, opts);
  const reprovision = await callReviewOperation(() => store.provisionPartition(db, window, opts));
  const pending = await readAllStore(db, "sealed_outbox");
  const record = await readKeyStore(db, `${LOCKOUT_ACCOUNT}:${store.PARTITION_RECEPTION}`);
  coord.dispose();
  return { recoveryReason: rehydrated.reason, reprovision, missingPartition: !record, count: pending.length, pending: pending[0]?.status === "pending", ciphertext: pending[0]?.ciphertextB64 };
}

function replaceSyntheticPartition(db, record) {
  return new Promise((resolve, reject) => {
    const tx = db.transaction("key_partitions", "readwrite");
    tx.objectStore("key_partitions").put(record);
    tx.oncomplete = () => resolve();
    tx.onabort = () => reject(tx.error);
  });
}

async function probePartitionIdentity(db, opts, original, changes) {
  await replaceSyntheticPartition(db, { ...original, ...changes });
  const result = await store.unlockPartition(db, window, opts);
  await replaceSyntheticPartition(db, original);
  return { reason: result.reason, unlocked: result.unlocked };
}

async function probeActiveDeviceMismatch(db, session, record, nowUtcMs) {
  await replaceSyntheticPartition(db, { ...record, deviceId: "another-device" });
  const result = await store.decryptOutboxEntry(db, window, session, { operationId: LOCKOUT_OPERATION_ID, nowUtcMs });
  await replaceSyntheticPartition(db, record);
  return { reason: result.reason, cleared: session.dek === null };
}

async function probeStoredIdentityChanges(db, opts, original) {
  const wrongAccount = await probePartitionIdentity(db, opts, original, { accountId: "another-account" });
  const wrongRolePartition = await probePartitionIdentity(db, opts, original, { partition: store.PARTITION_CLINICAL });
  return { wrongAccount, wrongRolePartition };
}

export async function inspectPartitionIdentityReview(baseUtc) {
  const db = await store.openOfflineDatabase(indexedDB);
  const coord = lock.createCrossTabLockCoordinator(window, "identity-review", () => {});
  const opts = reviewOptions(baseUtc, coord, "identity-review");
  const session = await store.provisionPartition(db, window, opts);
  const original = await readKeyStore(db, `${opts.accountId}:${opts.partition}`);
  const identity = await probeStoredIdentityChanges(db, opts, original);
  const wrongDevice = await probeActiveDeviceMismatch(db, session, original, baseUtc);
  const restored = await store.unlockPartition(db, window, opts);
  coord.dispose();
  return { ...identity, wrongDevice, restored: restored.unlocked };
}

async function seedReceiptOutbox(db, session, fixture) {
  const cases = fixture.cases.filter((c) => c.binding.deviceId === session.deviceId);
  for (const c of cases) {
    const result = await store.enqueueEncryptedOutbox(db, window, session, { operationId: c.binding.operationId, expectedRowVersion: "1", payload: { synthetic: true }, createdUtcMs: fixture.nowUtcMs, nowUtcMs: fixture.nowUtcMs });
    if (!result.ok) throw new Error(result.reason);
  }
  return cases;
}

function applyCoreReceipt(db, session, fixture, c, envelope = c.envelope) {
  return store.applyVerifiedReceiptToOutbox(db, window, session, { operationId: c.binding.operationId, envelope, keyset: fixture.keyset, nowUtcMs: fixture.nowUtcMs });
}

async function verifyCoreReceiptTransitions(db, session, fixture, cases) {
  const [accepted, conflict] = cases;
  const bad = await applyCoreReceipt(db, session, fixture, accepted, { ...accepted.envelope, signature: "invalid" });
  const pending = await store.listOutboxEntries(db, window, session, fixture);
  const a = await applyCoreReceipt(db, session, fixture, accepted);
  const c = await applyCoreReceipt(db, session, fixture, conflict);
  const reviewed = await store.markOutboxConflictReviewed(db, window, session, { operationId: conflict.binding.operationId, nowUtcMs: fixture.nowUtcMs });
  const persisted = await store.listOutboxEntries(db, window, session, fixture);
  return { invalidRejected: !bad.ok, pendingBefore: pending.entries.every((e) => e.status === "pending"), accepted: a.ok, conflict: c.ok, reviewed: reviewed.ok, persisted: persisted.entries.map((e) => [e.status, e.conflictReviewed]).sort() };
}

async function verifyCoreIsolation(db, session, fixture, opts) {
  session.clear();
  const locked = await store.listOutboxEntries(db, window, session, fixture);
  const wrongDevice = await store.rehydrateOnlineAuth(db, window, { ...opts, deviceId: "different-device" });
  const missingDevice = await store.rehydrateOnlineAuth(db, window, { ...opts, deviceId: undefined });
  const other = await store.provisionPartition(db, window, { ...opts, accountId: "other-synthetic-user" });
  const switched = await store.listOutboxEntries(db, window, other, fixture);
  const foreign = await applyCoreReceipt(db, other, fixture, fixture.cases[0]);
  return { locked: locked.reason, wrongDevice: wrongDevice.reason, missingDevice: missingDevice.reason, otherCount: switched.entries.length, foreign: foreign.reason };
}

export async function inspectDurableCoreReceiptReview(fixture) {
  const db = await store.openOfflineDatabase(indexedDB);
  const coordinator = lock.createCrossTabLockCoordinator(window, "durable-core-review", () => {});
  const binding = fixture.cases[0].binding;
  const opts = { ...reviewOptions(fixture.nowUtcMs, coordinator, binding.actorAccountId), deviceId: binding.deviceId };
  const session = await store.provisionPartition(db, window, opts);
  const cases = await seedReceiptOutbox(db, session, fixture);
  const transitions = await verifyCoreReceiptTransitions(db, session, fixture, cases);
  const isolation = await verifyCoreIsolation(db, session, fixture, opts);
  coordinator.dispose();
  return { transitions, isolation };
}
async function seedAdapterSession(adapter, nowUtcMs) {
  const accountId = "synthetic-adapter-review";
  const deviceId = "synthetic-adapter-device";
  const bootstrap = await adapter.bootstrapOfflinePartition({ accountId, deviceId, roles: ["Receptionist"], passphrase: "SyntheticReviewPin#1", serverLastOnlineAuthUtcMs: nowUtcMs, nowUtcMs });
  if (!bootstrap.ok) throw new Error(bootstrap.reason);
  const queued = await adapter.enqueueDurableOperation({ accountId, authorAccountId: accountId, deviceId, operationId: crypto.randomUUID(), expectedRowVersion: "1", operationType: "patient.update", resourceId: crypto.randomUUID(), summaryLabel: "Synthetic review", payload: { synthetic: true }, nowUtcMs });
  if (!queued.ok) throw new Error(queued.reason);
}

async function probeAdapterLockRace(adapter, nowUtcMs) {
  const original = navigator.locks.request.bind(navigator.locks);
  let locked;
  navigator.locks.request = (name, callback) => original(name, async (heldLock) => {
    const result = await callback(heldLock);
    if (!locked) locked = adapter.lockWorkspaceNow();
    return result;
  });
  try { return (await adapter.listDurableOperations(nowUtcMs)).length; }
  finally { navigator.locks.request = original; await locked; }
}

async function probeAdapterIdleExpiry(adapter) {
  const now = Date.now();
  await seedAdapterSession(adapter, now);
  const originalNow = Date.now;
  Date.now = () => now + 11 * 60000;
  try { return await adapter.getWorkspaceSecurityState(); }
  finally { Date.now = originalNow; }
}

export async function inspectAdapterBoundaryReview() {
  const adapter = await import("/js/clinicOfflineWorkspaceAdapter.js");
  const nowUtcMs = Date.now();
  await seedAdapterSession(adapter, nowUtcMs);
  const raceCount = await probeAdapterLockRace(adapter, nowUtcMs);
  const finalUnlocked = (await adapter.getWorkspaceSecurityState()).hasUnlockedSession;
  const expiredStatus = await probeAdapterIdleExpiry(adapter);
  return { idleStillUnlocked: expiredStatus.hasUnlockedSession, idlePendingCount: expiredStatus.pendingCount, raceCount, finalUnlocked };
}

async function seedPassiveScope(db, coord, nowUtcMs, accountId) {
  const session = await store.provisionPartition(db, window, reviewOptions(nowUtcMs, coord, accountId));
  const operationId = crypto.randomUUID();
  const enqueued = await store.enqueueEncryptedOutbox(db, window, session, { operationId, createdUtcMs: nowUtcMs, nowUtcMs, expectedRowVersion: "1", payload: { synthetic: true } });
  if (!enqueued.ok) throw new Error(enqueued.reason);
  return { session, operationId };
}

async function probePassiveReads(db, seeded, baseUtc) {
  const { session, operationId } = seeded;
  const nowUtcMs = baseUtc + 9 * 60000;
  const listed = await store.listOutboxEntries(db, window, session, { nowUtcMs, touchActivity: false });
  const decrypted = await store.decryptOutboxEntry(db, window, session, { operationId, nowUtcMs, touchActivity: false });
  const checked = await store.inspectOfflineSession(db, window, session, { nowUtcMs });
  const status = await store.inspectOfflineOutboxStatus(db, window, session, { nowUtcMs });
  return { listCount: listed.entries.length, decrypted: decrypted.ok, checked: checked.ok, pendingCount: status.pendingCount, activityUnchanged: session.lastActivityUtcMs === baseUtc };
}

export async function inspectPassiveStatusReview(baseUtc) {
  const db = await store.openOfflineDatabase(indexedDB);
  const coord = lock.createCrossTabLockCoordinator(window, "passive-status-review", () => {});
  await seedPassiveScope(db, coord, baseUtc, "other-synthetic-passive-account");
  const seeded = await seedPassiveScope(db, coord, baseUtc, "current-synthetic-passive-account");
  const reads = await probePassiveReads(db, seeded, baseUtc);
  const expired = await store.inspectOfflineOutboxStatus(db, window, seeded.session, { nowUtcMs: baseUtc + 10 * 60000 });
  coord.dispose();
  return { ...reads, expiryReason: expired.reason, unlockedAfterExpiry: seeded.session.isUnlocked, keyCleared: seeded.session.dek === null };
}

export async function inspectColdStartOfflineReloadReview() {
  const adapter = await import("/js/clinicOfflineWorkspaceAdapter.js");
  const now = Date.now();
  const copy = { account_id: "cold-start-account", device_id: "cold-start-device", roles: ["Receptionist"], patients: [{ patient_id: "10000000-0000-0000-0000-000000000001", clinic_number: "SYN-COLD", full_name: "Synthetic Cold Patient", is_active: true, row_version: "1" }] };
  const boot = await adapter.bootstrapOfflinePartition({ accountId: "cold-start-account", deviceId: "cold-start-device", roles: ["Receptionist"], passphrase: "ColdStartPin#2026!", serverLastOnlineAuthUtcMs: now, nowUtcMs: now, offlineCopyPayload: copy });
  await adapter.lockWorkspaceNow();
  const lockedRead = await adapter.readCachedOfflineCopy(now + 1000);
  const unlocked = await adapter.unlockOfflineWorkspace({ accountId: "cold-start-account", roles: ["Receptionist"], passphrase: "ColdStartPin#2026!", nowUtcMs: now + 2000 });
  const restored = await adapter.readCachedOfflineCopy(now + 2000);
  return { bootOk: boot.ok, lockedReason: lockedRead.reason, unlockOk: unlocked.ok, restoredAccount: restored.payload?.account_id, restoredCount: restored.payload?.patients?.length ?? 0 };
}

async function tryColdCase(adapter, accountId, roles, expOffsetMs, now) {
  const copy = { account_id: accountId, device_id: "cold-neg-dev", roles, last_online_auth_utc: new Date(now).toISOString(), unlock_expires_utc: new Date(now + expOffsetMs).toISOString(), patients: [] };
  await adapter.bootstrapOfflinePartition({ accountId, deviceId: "cold-neg-dev", roles: ["Receptionist"], passphrase: "ColdNegPin#2026!", serverLastOnlineAuthUtcMs: now, nowUtcMs: now, offlineCopyPayload: copy });
  await adapter.lockWorkspaceNow();
  const res = await adapter.unlockColdStartOfflineWorkspace({ accountId, passphrase: "ColdNegPin#2026!", nowUtcMs: now + 1000 });
  const state = await adapter.getWorkspaceSecurityState(now + 1000);
  return { ok: res.ok, reason: res.reason, roles: res.roles, unlocked: state.hasUnlockedSession, lockState: localStorage.getItem("janaki.lock.state") };
}

export async function inspectColdStartNegativeRoleAndExpiryReview() {
  const adapter = await import("/js/clinicOfflineWorkspaceAdapter.js");
  const now = Date.now();
  const emptyRole = await tryColdCase(adapter, "cold-empty-role", [], 3600000, now);
  const unknownRole = await tryColdCase(adapter, "cold-bad-role", ["SuperAdmin"], 3600000, now);
  const expired = await tryColdCase(adapter, "cold-expired", ["Dentist"], 500, now);
  const dentist = await tryColdCase(adapter, "cold-dentist", ["Dentist"], 3600000, now);
  return { emptyRole, unknownRole, expired, dentist };
}

async function evictKeyPartitionRecord(accountId) {
  const db = await store.openOfflineDatabase(indexedDB);
  await new Promise((res, rej) => {
    const tx = db.transaction("key_partitions", "readwrite");
    tx.objectStore("key_partitions").delete(`${accountId}:${store.PARTITION_RECEPTION}`);
    tx.oncomplete = res;
    tx.onerror = () => rej(tx.error);
  });
  return db;
}

async function readSealedOutboxRaw(db) {
  return await new Promise((res, rej) => {
    const tx = db.transaction("sealed_outbox", "readonly");
    const req = tx.objectStore("sealed_outbox").getAll();
    req.onsuccess = () => res(req.result);
    req.onerror = () => rej(req.error);
  });
}

async function seedE06SealedEntry(adapter, id, now) {
  const copy = { account_id: id, device_id: "e06-dev", roles: ["Receptionist"], last_online_auth_utc: new Date(now).toISOString(), unlock_expires_utc: new Date(now + 3600000).toISOString(), patients: [] };
  await adapter.bootstrapOfflinePartition({ accountId: id, deviceId: "e06-dev", roles: ["Receptionist"], passphrase: "E06Pin#2026!", serverLastOnlineAuthUtcMs: now, nowUtcMs: now, offlineCopyPayload: copy });
  await adapter.enqueueDurableOperation({ authorAccountId: id, deviceId: "e06-dev", operationId: crypto.randomUUID(), expectedRowVersion: "1", operationType: "patient.update", resourceId: crypto.randomUUID(), summaryLabel: "E06 Sealed Op", payload: { secretNote: "e06-plaintext-check" }, nowUtcMs: now });
  return copy;
}

export async function inspectE06RecoveryBoundaryReview() {
  const adapter = await import("/js/clinicOfflineWorkspaceAdapter.js");
  const now = Date.now();
  const id = "e06-recovery-account";
  const copy = await seedE06SealedEntry(adapter, id, now);
  const db = await evictKeyPartitionRecord(id);
  const cold = await adapter.unlockColdStartOfflineWorkspace({ accountId: id, passphrase: "E06Pin#2026!", nowUtcMs: now + 1000 });
  const reboot = await adapter.bootstrapOfflinePartition({ accountId: id, deviceId: "e06-dev", roles: ["Receptionist"], passphrase: "E06NewPin#2026!", serverLastOnlineAuthUtcMs: now + 2000, nowUtcMs: now + 2000, offlineCopyPayload: copy });
  const raw = await readSealedOutboxRaw(db);
  return { coldReason: cold.reason, rebootReason: reboot.reason, sealedCount: raw.length, plaintextAbsent: !JSON.stringify(raw).includes("e06-plaintext-check") };
}
async function probeCacheWrite(adapter, payload, nowUtcMs) {
  const write = await adapter.updateEncryptedOfflineCache(payload, nowUtcMs);
  const read = await adapter.readCachedOfflineCopy(nowUtcMs);
  return { write: write.ok, visible: read.payload?.marker ?? null };
}

export async function inspectAdapterCacheIdentityReview() {
  const adapter = await import("/js/clinicOfflineWorkspaceAdapter.js");
  const nowUtcMs = Date.now();
  await seedAdapterSession(adapter, nowUtcMs);
  const owned = { account_id: "synthetic-adapter-review", device_id: "synthetic-adapter-device", marker: "owned" };
  const valid = await probeCacheWrite(adapter, owned, nowUtcMs);
  const foreign = await probeCacheWrite(adapter, { ...owned, account_id: "other-account", marker: "foreign-account" }, nowUtcMs);
  const device = await probeCacheWrite(adapter, { ...owned, device_id: "other-device", marker: "foreign-device" }, nowUtcMs);
  return { valid, foreign, device };
}

async function seedLegacyForeignCache(opts) {
  const db = await store.openOfflineDatabase(indexedDB);
  const coordinator = lock.createCrossTabLockCoordinator(window, "legacy-foreign-cache", () => {});
  const session = await store.provisionPartition(db, window, { ...opts, lockCoordinator: coordinator });
  const entryId = `offline_copy:${opts.accountId}:${opts.deviceId}:${opts.partition}`;
  const result = await store.putEncryptedCacheEntry(db, window, session, { entryId, cachedUtcMs: opts.nowUtcMs, nowUtcMs: opts.nowUtcMs, payload: { account_id: "legacy-foreign", device_id: opts.deviceId, marker: "sealed-foreign" } });
  session.clear();
  coordinator.dispose();
  if (!result.ok) throw new Error(result.reason);
}

export async function inspectAdapterLegacyCacheIdentity() {
  const adapter = await import("/js/clinicOfflineWorkspaceAdapter.js");
  const opts = reviewOptions(Date.now(), null, "synthetic-cache-owner");
  const invalid = await adapter.bootstrapOfflinePartition({ ...opts, offlineCopyPayload: { account_id: "foreign-account", device_id: opts.deviceId } });
  await seedLegacyForeignCache(opts);
  const bootstrap = await adapter.bootstrapOfflinePartition(opts);
  const read = await adapter.readCachedOfflineCopy(opts.nowUtcMs);
  const status = await adapter.getWorkspaceSecurityState(opts.nowUtcMs);
  return { invalid: invalid.reason, bootstrap: bootstrap.ok, read: read.reason, exposed: read.payload !== null, unlocked: status.hasUnlockedSession };
}
