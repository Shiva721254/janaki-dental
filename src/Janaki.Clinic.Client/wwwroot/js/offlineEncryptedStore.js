// WP06 Role-separated encrypted IndexedDB storage & durable offline outbox (SS-STD-001 v1.0).
import {
  MIN_PBKDF2_ITERATIONS,
  SALT_BYTES,
  toBase64,
  fromBase64,
  randomBytes,
  deriveKekFromPassphrase,
  generateAndWrapDataKey,
  unwrapDataKey,
  rewrapDataKey,
  encryptJsonPayload,
  decryptJsonPayload
} from "./offlineCrypto.js";
import { LOCK_NOW_EVENT, OFFLINE_MUTEX_NAME, runWithWebLock } from "./offlineLockCoordinator.js";
import { applyReceiptToOutboxEntry } from "./offlineReceiptVerifier.js";

export const DB_NAME = "janaki-clinic-offline-v1";
export const DB_VERSION = 1;
export const PARTITION_RECEPTION = "reception_schedule";
export const PARTITION_CLINICAL = "clinical";
export const CLOCK_ANCHOR_KEY = "__device_clock_anchor__";
export const EXPIRED_OUTBOX_BANNER = "Sync Required - Offline Window Expired";
const OUTBOX_INTEGRITY_BANNER = "Sync Required - Offline Data Integrity Check";

const HOUR_MS = 3600 * 1000;
const DAY_MS = 24 * HOUR_MS;
const IDLE_TIMEOUT_MS = 10 * 60 * 1000;
const MIN_UNLOCK_MS = 12 * HOUR_MS;
const MAX_UNLOCK_MS = 7 * DAY_MS;
const DEFAULT_UNLOCK_MS = 24 * HOUR_MS;
const RETENTION_MS = 7 * DAY_MS;
const ROLLBACK_TOLERANCE_MS = 5 * 60 * 1000;
const MAX_FAILED_UNLOCKS = 5;

const CLINICAL_ROLES = new Set(["Dentist", "DentalAssistant"]);
const STAFF_ROLES = new Set(["Receptionist", "Dentist", "DentalAssistant", "Administrator", "Owner"]);

export function assertRoleAllowsPartition(roles, partition) {
  const list = Array.isArray(roles) ? roles : [];
  const allowed = partition === PARTITION_RECEPTION
    ? list.some((r) => STAFF_ROLES.has(r))
    : partition === PARTITION_CLINICAL && list.some((r) => CLINICAL_ROLES.has(r));
  if (!allowed) throw new Error("role_partition_denied");
}

export function assertValidLockCoordinator(lockCoordinator) {
  const valid = lockCoordinator && typeof lockCoordinator.verifyEpoch === "function"
    && typeof lockCoordinator.syncUnlockedState === "function"
    && typeof lockCoordinator.getObservedEpoch === "function"
    && typeof lockCoordinator.getObservedGeneration === "function"
    && typeof lockCoordinator.lockNow === "function";
  if (!valid) throw new Error("lock_coordinator_required");
}

export function validateUnlockWindowMs(windowMs = DEFAULT_UNLOCK_MS) {
  if (!Number.isSafeInteger(windowMs) || windowMs < MIN_UNLOCK_MS || windowMs > MAX_UNLOCK_MS) {
    throw new Error("invalid_offline_unlock_window");
  }
  return windowMs;
}

export function openOfflineDatabase(indexedDb) {
  return new Promise((resolve, reject) => {
    const req = indexedDb.open(DB_NAME, DB_VERSION);
    req.onupgradeneeded = () => createObjectStores(req.result);
    req.onsuccess = () => resolve(req.result);
    req.onerror = () => reject(req.error ?? new Error("indexeddb_open_failed"));
  });
}

function createObjectStores(db) {
  if (!db.objectStoreNames.contains("key_partitions")) db.createObjectStore("key_partitions", { keyPath: "partitionKey" });
  if (!db.objectStoreNames.contains("read_cache")) db.createObjectStore("read_cache", { keyPath: "entryId" });
  if (!db.objectStoreNames.contains("sealed_outbox")) db.createObjectStore("sealed_outbox", { keyPath: "operationId" });
}

function idbReq(request) {
  return new Promise((resolve, reject) => {
    request.onsuccess = () => resolve(request.result);
    request.onerror = () => reject(request.error ?? new Error("indexeddb_request_failed"));
  });
}

function abortTxAndReject(tx, reject, err) {
  try {
    tx.abort();
  } catch {
    // ignore abort race
  }
  reject(err);
}

function runIdbTx(db, storeNames, mode, work) {
  return new Promise((resolve, reject) => {
    const tx = db.transaction(storeNames, mode);
    let result;
    tx.oncomplete = () => resolve(result);
    tx.onabort = () => reject(tx.error ?? new Error("indexeddb_transaction_aborted"));
    tx.onerror = () => reject(tx.error ?? new Error("indexeddb_transaction_failed"));
    Promise.resolve(work(tx)).then((r) => { result = r; }, (err) => abortTxAndReject(tx, reject, err));
  });
}

function readAll(tx, storeName) {
  return idbReq(tx.objectStore(storeName).getAll());
}

function readOne(tx, storeName, key) {
  return idbReq(tx.objectStore(storeName).get(key));
}

export function createOfflineSession({ accountId, deviceId, roles, partition, dek, lockCoordinator, nowUtcMs }) {
  assertValidLockCoordinator(lockCoordinator);
  if (typeof deviceId !== "string" || deviceId.length === 0) throw new Error("device_id_required");
  const session = { accountId, deviceId, roles, partition, dek, lockCoordinator, lastActivityUtcMs: nowUtcMs, isUnlocked: Boolean(dek) };
  session.lockEpoch = lockCoordinator.getObservedEpoch();
  session.lockGeneration = lockCoordinator.getObservedGeneration();
  session.clear = () => clearSessionMemory(session);
  return session;
}

function clearSessionMemory(session) {
  session.dek = null;
  session.isUnlocked = false;
}

function resolveServerAuthTimestamp(serverLastOnlineAuthUtcMs, nowUtcMs) {
  const authUtcMs = serverLastOnlineAuthUtcMs;
  if (!Number.isSafeInteger(nowUtcMs) || nowUtcMs <= 0 || !Number.isSafeInteger(authUtcMs) || authUtcMs <= 0 || authUtcMs > nowUtcMs + ROLLBACK_TOLERANCE_MS) {
    throw new Error("invalid_server_auth_timestamp");
  }
  if (nowUtcMs - authUtcMs >= DEFAULT_UNLOCK_MS) throw new Error("offline_window_expired");
  return authUtcMs;
}

export async function provisionPartition(db, env, opts) {
  const { accountId, deviceId, roles, partition, passphrase, serverLastOnlineAuthUtcMs, nowUtcMs, lockCoordinator, iterations = MIN_PBKDF2_ITERATIONS } = opts;
  assertRoleAllowsPartition(roles, partition);
  assertValidLockCoordinator(lockCoordinator);
  if (typeof deviceId !== "string" || deviceId.length === 0) throw new Error("device_id_required");
  const authUtcMs = resolveServerAuthTimestamp(serverLastOnlineAuthUtcMs, nowUtcMs);
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, () =>
    executeProvision(db, env, { accountId, deviceId, roles, partition, passphrase, authUtcMs, nowUtcMs, lockCoordinator, iterations })
  );
}

async function executeProvision(db, env, p) {
  await ensureProvisionAllowed(db, p.accountId, p.partition, p.nowUtcMs);
  const salt = randomBytes(env.crypto, SALT_BYTES);
  const kek = await deriveKekFromPassphrase(env.crypto.subtle, p.passphrase, salt, p.iterations);
  const { ivB64, wrappedKeyB64, dek } = await generateAndWrapDataKey(env.crypto, kek);
  const rec = buildPartitionRecord(p.accountId, p.deviceId, p.partition, salt, p.iterations, ivB64, wrappedKeyB64, p.authUtcMs, p.nowUtcMs);
  await persistPartitionAndClock(db, rec, p.nowUtcMs);
  p.lockCoordinator.syncUnlockedState(p.accountId);
  return createOfflineSession({ accountId: p.accountId, deviceId: p.deviceId, roles: p.roles, partition: p.partition, dek, lockCoordinator: p.lockCoordinator, nowUtcMs: p.nowUtcMs });
}

async function readProvisionCheck(db, accountId, partition) {
  return await runIdbTx(db, ["key_partitions", "sealed_outbox"], "readonly", async (tx) => {
    const existing = await readOne(tx, "key_partitions", `${accountId}:${partition}`);
    const anchor = await readOne(tx, "key_partitions", CLOCK_ANCHOR_KEY);
    const outbox = await readAll(tx, "sealed_outbox");
    const hasUnsynced = outbox.some((r) => r.authorAccountId === accountId && r.partition === partition && r.status !== "accepted");
    return { existing, anchor, hasUnsynced };
  });
}

async function ensureProvisionAllowed(db, accountId, partition, nowUtcMs) {
  if (!Number.isSafeInteger(nowUtcMs) || nowUtcMs <= 0) throw new Error("invalid_timestamp");
  const check = await readProvisionCheck(db, accountId, partition);
  if (check.hasUnsynced) throw new Error("unsynced_outbox_exists_rekey_required");
  if (check.existing) throw new Error("partition_already_exists_online_reauth_required");
  const anchorErr = validateGlobalClockAnchor(check.anchor, nowUtcMs);
  if (anchorErr) throw new Error(anchorErr);
}

function validateRehydrateIdentity(record, deviceId) {
  if (typeof deviceId !== "string" || !deviceId) return "device_id_required";
  return validatePartitionMetadata(record) ?? (record.deviceId === deviceId ? null : "device_identity_mismatch");
}

export async function rehydrateOnlineAuth(db, env, opts) {
  const { accountId, deviceId, roles, partition, passphrase, serverLastOnlineAuthUtcMs, nowUtcMs, lockCoordinator } = opts;
  assertRoleAllowsPartition(roles, partition);
  assertValidLockCoordinator(lockCoordinator);
  const authUtcMs = resolveServerAuthTimestamp(serverLastOnlineAuthUtcMs, nowUtcMs);
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, () =>
    executeRehydrateOnlineAuth(db, env, { accountId, deviceId, roles, partition, passphrase, authUtcMs, nowUtcMs, lockCoordinator })
  );
}

async function executeRehydrateOnlineAuth(db, env, p) {
  if (typeof p.deviceId !== "string" || !p.deviceId) return { unlocked: false, reason: "device_id_required" };
  const { existing: record, anchor, hasUnsynced } = await readProvisionCheck(db, p.accountId, p.partition);
  if (!record) return { unlocked: false, reason: hasUnsynced ? "recovery_key_required" : "storage_evicted_or_missing" };
  const metaErr = validateRehydrateIdentity(record, p.deviceId) ?? validateGlobalClockAnchor(anchor, p.nowUtcMs, true);
  if (metaErr) return { unlocked: false, reason: metaErr };
  if (p.authUtcMs < record.lastOnlineAuthUtcMs) return { unlocked: false, reason: "stale_server_auth_timestamp" };
  if (!record.hasWrappedCredential || record.failedUnlockCount >= MAX_FAILED_UNLOCKS) return { unlocked: false, reason: "recovery_key_required" };
  const refreshed = { ...record, lastOnlineAuthUtcMs: p.authUtcMs, lastObservedUtcMs: Math.max(record.lastObservedUtcMs, p.authUtcMs, p.nowUtcMs), failedUnlockCount: 0 };
  return await attemptUnwrap(db, env, refreshed, p.roles, p.passphrase, p.nowUtcMs, p.lockCoordinator);
}

export async function rotatePartitionPassphrase(db, env, opts) {
  const { accountId, roles, partition, currentPassphrase, newPassphrase, nowUtcMs, lockCoordinator, unlockWindowMs = DEFAULT_UNLOCK_MS, iterations = MIN_PBKDF2_ITERATIONS } = opts;
  assertRoleAllowsPartition(roles, partition);
  assertValidLockCoordinator(lockCoordinator);
  const limitMs = validateUnlockWindowMs(unlockWindowMs);
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, () =>
    verifyAndRotatePassphrase(db, env, { accountId, roles, partition, currentPassphrase, newPassphrase, nowUtcMs, lockCoordinator, limitMs, iterations })
  );
}

async function verifyAndRotatePassphrase(db, env, p) {
  const { record, anchor } = await readPartitionAndAnchor(db, `${p.accountId}:${p.partition}`);
  const policyErr = record ? evaluatePartitionPolicy(record, anchor, p.nowUtcMs, p.limitMs) : "storage_evicted_or_missing";
  if (policyErr) return { rotated: false, reason: policyErr };
  return await executePassphraseRotation(db, env, record, p);
}

async function rewrapAndBuildRotatedSession(db, env, record, p) {
  const oldKek = await deriveKekFromPassphrase(env.crypto.subtle, p.currentPassphrase, fromBase64(record.saltB64), record.iterations);
  const newSalt = randomBytes(env.crypto, SALT_BYTES);
  const newKek = await deriveKekFromPassphrase(env.crypto.subtle, p.newPassphrase, newSalt, p.iterations);
  const { ivB64, wrappedKeyB64, dek } = await rewrapDataKey(env.crypto, oldKek, newKek, record.wrappedKeyB64, record.ivB64);
  await persistPartitionAndClock(db, buildRotatedRecord(record, newSalt, p.iterations, ivB64, wrappedKeyB64, p.nowUtcMs), p.nowUtcMs);
  p.lockCoordinator.syncUnlockedState(record.accountId);
  return createOfflineSession({ accountId: record.accountId, deviceId: record.deviceId, roles: p.roles, partition: record.partition, dek, lockCoordinator: p.lockCoordinator, nowUtcMs: p.nowUtcMs });
}

async function executePassphraseRotation(db, env, record, p) {
  try {
    const session = await rewrapAndBuildRotatedSession(db, env, record, p);
    return { rotated: true, reason: "ok", session };
  } catch {
    return { rotated: false, reason: "invalid_local_credential" };
  }
}

function buildRotatedRecord(record, newSalt, iterations, ivB64, wrappedKeyB64, nowUtcMs) {
  // Preserve original lastOnlineAuthUtcMs: rotation must never extend the offline authorization window.
  return {
    ...record, saltB64: toBase64(newSalt), iterations, ivB64, wrappedKeyB64,
    lastObservedUtcMs: Math.max(record.lastObservedUtcMs, nowUtcMs),
    failedUnlockCount: 0, hasWrappedCredential: true
  };
}

function buildPartitionRecord(accountId, deviceId, partition, salt, iterations, ivB64, wrappedKeyB64, authUtcMs, nowUtcMs) {
  return {
    partitionKey: `${accountId}:${partition}`, accountId, deviceId, partition,
    saltB64: toBase64(salt), iterations, ivB64, wrappedKeyB64,
    lastOnlineAuthUtcMs: authUtcMs, lastObservedUtcMs: Math.max(authUtcMs, nowUtcMs),
    failedUnlockCount: 0, hasWrappedCredential: true
  };
}

export async function unlockPartition(db, env, opts) {
  const { accountId, roles, partition, passphrase, nowUtcMs, lockCoordinator, unlockWindowMs = DEFAULT_UNLOCK_MS } = opts;
  assertRoleAllowsPartition(roles, partition);
  assertValidLockCoordinator(lockCoordinator);
  const limitMs = validateUnlockWindowMs(unlockWindowMs);
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, () =>
    executeUnlockPartition(db, env, { accountId, roles, partition, passphrase, nowUtcMs, lockCoordinator, limitMs })
  );
}

async function executeUnlockPartition(db, env, p) {
  const { record, anchor } = await readPartitionAndAnchor(db, `${p.accountId}:${p.partition}`);
  if (!record) return { unlocked: false, reason: "storage_evicted_or_missing" };
  const policyError = evaluatePartitionPolicy(record, anchor, p.nowUtcMs, p.limitMs);
  if (policyError) return { unlocked: false, reason: policyError };
  return await attemptUnwrap(db, env, record, p.roles, p.passphrase, p.nowUtcMs, p.lockCoordinator);
}

async function readPartitionAndAnchor(db, partitionKey) {
  return await runIdbTx(db, ["key_partitions"], "readonly", async (tx) => ({
    record: await readOne(tx, "key_partitions", partitionKey),
    anchor: await readOne(tx, "key_partitions", CLOCK_ANCHOR_KEY)
  }));
}

async function persistPartitionAndClock(db, record, nowUtcMs) {
  await runIdbTx(db, ["key_partitions"], "readwrite", async (tx) => {
    const currentAnchor = await readOne(tx, "key_partitions", CLOCK_ANCHOR_KEY);
    const prevGlobal = Number.isSafeInteger(currentAnchor?.lastObservedUtcMs) ? currentAnchor.lastObservedUtcMs : 0;
    const nextObserved = Math.max(prevGlobal, record.lastObservedUtcMs, nowUtcMs);
    await idbReq(tx.objectStore("key_partitions").put({ ...record, lastObservedUtcMs: Math.max(record.lastObservedUtcMs, nowUtcMs) }));
    await idbReq(tx.objectStore("key_partitions").put({ partitionKey: CLOCK_ANCHOR_KEY, lastObservedUtcMs: nextObserved }));
  });
}

function validateGlobalClockAnchor(anchor, nowUtcMs, requirePresent = false) {
  if (!anchor) return requirePresent ? "corrupt_auth_metadata" : null;
  if (!Number.isSafeInteger(anchor.lastObservedUtcMs) || anchor.lastObservedUtcMs <= 0) return "corrupt_auth_metadata";
  if (anchor.lastObservedUtcMs - nowUtcMs > ROLLBACK_TOLERANCE_MS) return "clock_rollback_detected";
  return null;
}

function hasValidPartitionIdentity(record) {
  return typeof record.accountId === "string" && record.accountId.length > 0
    && typeof record.deviceId === "string" && record.deviceId.length > 0
    && (record.partition === PARTITION_RECEPTION || record.partition === PARTITION_CLINICAL)
    && record.partitionKey === `${record.accountId}:${record.partition}`;
}

function validatePartitionMetadata(record) {
  if (!record || typeof record !== "object" || !hasValidPartitionIdentity(record)) return "corrupt_auth_metadata";
  const validNums = Number.isSafeInteger(record.lastOnlineAuthUtcMs) && record.lastOnlineAuthUtcMs > 0
    && Number.isSafeInteger(record.lastObservedUtcMs) && record.lastObservedUtcMs >= record.lastOnlineAuthUtcMs
    && Number.isSafeInteger(record.failedUnlockCount) && record.failedUnlockCount >= 0
    && Number.isSafeInteger(record.iterations) && record.iterations >= MIN_PBKDF2_ITERATIONS;
  if (!validNums || typeof record.hasWrappedCredential !== "boolean") return "corrupt_auth_metadata";
  if (record.hasWrappedCredential && (!record.saltB64 || !record.ivB64 || !record.wrappedKeyB64)) return "corrupt_auth_metadata";
  return null;
}

function evaluatePartitionPolicy(record, globalAnchor, nowUtcMs, limitMs) {
  if (!Number.isSafeInteger(nowUtcMs) || nowUtcMs <= 0) return "invalid_timestamp";
  const metaErr = validatePartitionMetadata(record) ?? validateGlobalClockAnchor(globalAnchor, nowUtcMs, true);
  if (metaErr) return metaErr;
  if (!record.hasWrappedCredential || record.failedUnlockCount >= MAX_FAILED_UNLOCKS) return "local_unlock_locked_out";
  const anchorMs = Math.max(record.lastOnlineAuthUtcMs, record.lastObservedUtcMs, globalAnchor.lastObservedUtcMs);
  if (anchorMs - nowUtcMs > ROLLBACK_TOLERANCE_MS) return "clock_rollback_detected";
  if (nowUtcMs - record.lastOnlineAuthUtcMs >= limitMs) return "offline_window_expired";
  return null;
}

async function attemptUnwrap(db, env, record, roles, passphrase, nowUtcMs, lockCoordinator) {
  try {
    const kek = await deriveKekFromPassphrase(env.crypto.subtle, passphrase, fromBase64(record.saltB64), record.iterations);
    const dek = await unwrapDataKey(env.crypto.subtle, record.wrappedKeyB64, record.ivB64, kek);
    await persistPartitionAndClock(db, { ...record, failedUnlockCount: 0, lastObservedUtcMs: Math.max(record.lastObservedUtcMs, nowUtcMs) }, nowUtcMs);
    lockCoordinator.syncUnlockedState(record.accountId);
    const session = createOfflineSession({ accountId: record.accountId, deviceId: record.deviceId, roles, partition: record.partition, dek, lockCoordinator, nowUtcMs });
    return { unlocked: true, reason: "ok", session };
  } catch {
    return await recordFailedUnlock(db, record, nowUtcMs, lockCoordinator);
  }
}

async function recordFailedUnlock(db, record, nowUtcMs, lockCoordinator) {
  const nextCount = record.failedUnlockCount + 1;
  const lockedOut = nextCount >= MAX_FAILED_UNLOCKS;
  const updated = {
    ...record, failedUnlockCount: nextCount, lastObservedUtcMs: Math.max(record.lastObservedUtcMs, nowUtcMs),
    hasWrappedCredential: !lockedOut && record.hasWrappedCredential, wrappedKeyB64: lockedOut ? null : record.wrappedKeyB64
  };
  await persistPartitionAndClock(db, updated, nowUtcMs);
  if (lockedOut) lockCoordinator.broadcastLockedInMutex?.(LOCK_NOW_EVENT, null);
  return { unlocked: false, reason: lockedOut ? "local_unlock_locked_out" : "invalid_local_credential" };
}

function lockSessionAndReturn(session, reason, broadcastGlobal = false) {
  session.clear();
  if (broadcastGlobal) session.lockCoordinator.broadcastLockedInMutex?.(LOCK_NOW_EVENT, null);
  return reason;
}

async function assertSessionActive(db, session, nowUtcMs, unlockWindowMs = DEFAULT_UNLOCK_MS, touchActivity = true) {
  if (!session || !session.isUnlocked || !session.dek) return "session_locked";
  assertValidLockCoordinator(session.lockCoordinator);
  if (session.lockEpoch !== session.lockCoordinator.getObservedEpoch() || session.lockGeneration !== session.lockCoordinator.getObservedGeneration()) return lockSessionAndReturn(session, "session_locked");
  if (!session.lockCoordinator.verifyEpoch(session.accountId)) return lockSessionAndReturn(session, "session_locked");
  if (nowUtcMs - session.lastActivityUtcMs >= IDLE_TIMEOUT_MS) return lockSessionAndReturn(session, "inactivity_timeout", true);
  return await verifyPartitionAndAdvanceClock(db, session, nowUtcMs, unlockWindowMs, touchActivity);
}

async function verifyPartitionAndAdvanceClock(db, session, nowUtcMs, unlockWindowMs, touchActivity) {
  const { record, anchor } = await readPartitionAndAnchor(db, `${session.accountId}:${session.partition}`);
  if (record && record.deviceId !== session.deviceId) return lockSessionAndReturn(session, "corrupt_auth_metadata");
  const policyErr = record ? evaluatePartitionPolicy(record, anchor, nowUtcMs, validateUnlockWindowMs(unlockWindowMs)) : "storage_evicted_or_missing";
  if (policyErr) return lockSessionAndReturn(session, policyErr);
  await persistPartitionAndClock(db, record, nowUtcMs);
  if (!session.isUnlocked || !session.dek) return "session_locked";
  if (touchActivity) session.lastActivityUtcMs = Math.max(session.lastActivityUtcMs, nowUtcMs);
  return null;
}

function validateReadCacheTimestamp(cachedUtcMs, nowUtcMs) {
  if (!Number.isSafeInteger(cachedUtcMs) || cachedUtcMs <= 0 || cachedUtcMs > nowUtcMs + ROLLBACK_TOLERANCE_MS) {
    return "invalid_cache_timestamp";
  }
  return nowUtcMs - cachedUtcMs > RETENTION_MS ? "cached_record_expired" : null;
}

async function persistEncryptedCacheEntry(db, env, session, { entryId, cachedUtcMs, payload }) {
  const aad = `cache|${session.partition}|${session.accountId}|${entryId}|t${cachedUtcMs}`;
  const enc = await encryptJsonPayload(env.crypto, session.dek, payload, aad);
  const rec = { entryId, partition: session.partition, ownerAccountId: session.accountId, cachedUtcMs, ...enc };
  await runIdbTx(db, ["read_cache"], "readwrite", (tx) => idbReq(tx.objectStore("read_cache").put(rec)));
  return { ok: true };
}

export async function putEncryptedCacheEntry(db, env, session, { entryId, cachedUtcMs, payload, nowUtcMs, unlockWindowMs = DEFAULT_UNLOCK_MS }) {
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, async () => {
    const err = await assertSessionActive(db, session, nowUtcMs, unlockWindowMs);
    if (err) return { ok: false, reason: err };
    const cacheError = validateReadCacheTimestamp(cachedUtcMs, nowUtcMs);
    if (cacheError) return { ok: false, reason: cacheError };
    return await persistEncryptedCacheEntry(db, env, session, { entryId, cachedUtcMs, payload });
  });
}

export async function getDecryptedCacheEntry(db, env, session, { entryId, nowUtcMs, unlockWindowMs = DEFAULT_UNLOCK_MS }) {
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, async () => {
    const err = await assertSessionActive(db, session, nowUtcMs, unlockWindowMs);
    if (err) return { ok: false, reason: err };
    const rec = await runIdbTx(db, ["read_cache"], "readonly", (tx) => readOne(tx, "read_cache", entryId));
    if (!rec || rec.partition !== session.partition || rec.ownerAccountId !== session.accountId) return { ok: false, reason: "storage_evicted_or_missing" };
    const cacheError = validateReadCacheTimestamp(rec.cachedUtcMs, nowUtcMs);
    if (cacheError) return { ok: false, reason: cacheError };
    return await tryDecryptRecord(env.crypto.subtle, session.dek, rec, `cache|${rec.partition}|${rec.ownerAccountId}|${rec.entryId}|t${rec.cachedUtcMs}`);
  });
}

function isInvalidOutboxTimestamp(createdUtcMs, nowUtcMs) {
  return !Number.isSafeInteger(createdUtcMs) || createdUtcMs <= 0 || createdUtcMs > nowUtcMs + ROLLBACK_TOLERANCE_MS;
}

function checkNewOutboxTimestamp(createdUtcMs, nowUtcMs) {
  if (isInvalidOutboxTimestamp(createdUtcMs, nowUtcMs)) return { ok: false, reason: "invalid_outbox_timestamp" };
  if (nowUtcMs - createdUtcMs > RETENTION_MS) return { ok: false, reason: "offline_window_expired_sync_required", bannerMessage: EXPIRED_OUTBOX_BANNER };
  return null;
}

export async function enqueueEncryptedOutbox(db, env, session, { operationId, expectedRowVersion, createdUtcMs, payload, nowUtcMs, unlockWindowMs = DEFAULT_UNLOCK_MS }) {
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, async () => {
    const err = await assertSessionActive(db, session, nowUtcMs, unlockWindowMs);
    if (err) return { ok: false, reason: err };
    const timestampError = checkNewOutboxTimestamp(createdUtcMs, nowUtcMs);
    if (timestampError) return timestampError;
    const aad = `outbox|${operationId}|${session.accountId}|${session.deviceId}|${session.partition}|v${expectedRowVersion}|t${createdUtcMs}`;
    const enc = await encryptJsonPayload(env.crypto, session.dek, payload, aad);
    const record = { operationId, authorAccountId: session.accountId, deviceId: session.deviceId, partition: session.partition, expectedRowVersion, createdUtcMs, retryCount: 0, status: "pending", ...enc };
    return await persistOutboxEntryAtomic(db, record, nowUtcMs);
  });
}

async function persistOutboxEntryAtomic(db, record, nowUtcMs) {
  try {
    return await runIdbTx(db, ["sealed_outbox"], "readwrite", (tx) => addOutboxInTx(tx, record, nowUtcMs));
  } catch (e) {
    return { ok: false, reason: e?.name === "ConstraintError" ? "duplicate_operation_id" : "indexeddb_write_failed" };
  }
}

function checkPendingOutboxTimestamps(entries, nowUtcMs) {
  const pending = entries.filter((entry) => entry.status !== "accepted");
  if (pending.some((entry) => isInvalidOutboxTimestamp(entry.createdUtcMs, nowUtcMs))) {
    return { ok: false, reason: "outbox_integrity_check_required", bannerMessage: OUTBOX_INTEGRITY_BANNER };
  }
  if (pending.some((entry) => nowUtcMs - entry.createdUtcMs > RETENTION_MS)) {
    return { ok: false, reason: "offline_window_expired_sync_required", bannerMessage: EXPIRED_OUTBOX_BANNER };
  }
  return null;
}

async function addOutboxInTx(tx, record, nowUtcMs) {
  const existing = await readAll(tx, "sealed_outbox");
  const pendingError = checkPendingOutboxTimestamps(existing, nowUtcMs);
  if (pendingError) return pendingError;
  if (existing.some((e) => e.operationId === record.operationId)) return { ok: false, reason: "duplicate_operation_id" };
  await idbReq(tx.objectStore("sealed_outbox").add(record));
  return { ok: true, record };
}

export async function decryptOutboxEntry(db, env, session, { operationId, nowUtcMs, unlockWindowMs = DEFAULT_UNLOCK_MS, touchActivity = true }) {
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, async () => {
    const err = await assertSessionActive(db, session, nowUtcMs, unlockWindowMs, touchActivity);
    if (err) return { ok: false, reason: err };
    const rec = await runIdbTx(db, ["sealed_outbox"], "readonly", (tx) => readOne(tx, "sealed_outbox", operationId));
    if (!rec || rec.authorAccountId !== session.accountId || rec.deviceId !== session.deviceId || rec.partition !== session.partition) return { ok: false, reason: "outbox_entry_not_accessible" };
    const aad = `outbox|${rec.operationId}|${rec.authorAccountId}|${rec.deviceId}|${rec.partition}|v${rec.expectedRowVersion}|t${rec.createdUtcMs}`;
    const dec = await tryDecryptRecord(env.crypto.subtle, session.dek, rec, aad);
    if (!session.isUnlocked || !session.dek) return { ok: false, reason: "session_locked" };
    return dec.ok ? { ok: true, status: rec.status, deviceId: rec.deviceId, expectedRowVersion: rec.expectedRowVersion, payload: dec.payload } : dec;
  });
}

async function tryDecryptRecord(subtle, dek, rec, aad) {
  try {
    const payload = await decryptJsonPayload(subtle, dek, rec.ivB64, rec.ciphertextB64, aad);
    return { ok: true, payload };
  } catch {
    return { ok: false, reason: "storage_evicted_or_corrupted" };
  }
}

export async function runRetentionSweep(db, env, nowUtcMs) {
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, () =>
    runIdbTx(db, ["read_cache", "sealed_outbox"], "readwrite", async (tx) => {
      const purgedReadCacheCount = await purgeExpiredCacheInTx(tx, nowUtcMs);
      return await summarizeOutboxInTx(tx, nowUtcMs, purgedReadCacheCount);
    })
  );
}

async function purgeExpiredCacheInTx(tx, nowUtcMs) {
  const entries = await readAll(tx, "read_cache");
  let count = 0;
  for (const entry of entries) {
    if (nowUtcMs - entry.cachedUtcMs > RETENTION_MS) {
      await idbReq(tx.objectStore("read_cache").delete(entry.entryId));
      count += 1;
    }
  }
  return count;
}

async function summarizeOutboxInTx(tx, nowUtcMs, purgedReadCacheCount) {
  const outbox = await readAll(tx, "sealed_outbox");
  const unsynced = outbox.filter((e) => e.status !== "accepted");
  const hasExpired = unsynced.some((e) => nowUtcMs - e.createdUtcMs > RETENTION_MS);
  const pendingError = checkPendingOutboxTimestamps(outbox, nowUtcMs);
  return {
    purgedReadCacheCount, preservedUnsyncedOutboxCount: unsynced.length,
    hasExpiredUnsyncedOutbox: hasExpired, newOfflineWritesBlocked: Boolean(pendingError),
    bannerMessage: pendingError?.bannerMessage ?? null
  };
}

// Only the active account, device and partition may inspect or transition its sealed entries.
function ownsOutboxEntry(entry, session) {
  return entry && entry.authorAccountId === session.accountId
    && entry.deviceId === session.deviceId && entry.partition === session.partition;
}

function outboxMetadata(entry) {
  const { operationId, authorAccountId, deviceId, expectedRowVersion, createdUtcMs, status, syncReceiptId, serverRowVersion, conflictReviewed } = entry;
  return { operationId, authorAccountId, deviceId, expectedRowVersion: String(expectedRowVersion), createdUtcMs, status, syncReceiptId: syncReceiptId ?? null, serverRowVersion: serverRowVersion ?? null, conflictReviewed: conflictReviewed === true };
}

export async function listOutboxEntries(db, env, session, { nowUtcMs, unlockWindowMs = DEFAULT_UNLOCK_MS, touchActivity = true }) {
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, async () => {
    const err = await assertSessionActive(db, session, nowUtcMs, unlockWindowMs, touchActivity);
    if (err) return { ok: false, reason: err, entries: [] };
    const entries = await runIdbTx(db, ["sealed_outbox"], "readonly", (tx) => readAll(tx, "sealed_outbox"));
    if (!session.isUnlocked || !session.dek) return { ok: false, reason: "session_locked", entries: [] };
    return { ok: true, entries: entries.filter((entry) => ownsOutboxEntry(entry, session)).map(outboxMetadata) };
  });
}

async function readOwnedOutboxEntry(db, session, operationId) {
  const entry = await runIdbTx(db, ["sealed_outbox"], "readonly", (tx) => readOne(tx, "sealed_outbox", operationId));
  return ownsOutboxEntry(entry, session) ? entry : null;
}

function outboxAad(entry) {
  return `outbox|${entry.operationId}|${entry.authorAccountId}|${entry.deviceId}|${entry.partition}|v${entry.expectedRowVersion}|t${entry.createdUtcMs}`;
}

async function replaceUnchangedOutboxEntry(db, prior, next) {
  return await runIdbTx(db, ["sealed_outbox"], "readwrite", async (tx) => {
    const current = await readOne(tx, "sealed_outbox", prior.operationId);
    if (JSON.stringify(current) !== JSON.stringify(prior)) return { ok: false, reason: "outbox_changed" };
    await idbReq(tx.objectStore("sealed_outbox").put(next));
    return { ok: true };
  });
}

async function verifyAndPersistOutboxReceipt(db, env, session, entry, opts) {
  const decrypted = await tryDecryptRecord(env.crypto.subtle, session.dek, entry, outboxAad(entry));
  if (!decrypted.ok) return decrypted;
  const binding = { operationId: entry.operationId, actorAccountId: session.accountId, deviceId: session.deviceId };
  const result = await applyReceiptToOutboxEntry(env.crypto.subtle, entry, opts.envelope, opts.keyset, binding, opts.nowUtcMs);
  if (!result.ok) return { ok: false, reason: result.reason };
  const persisted = await replaceUnchangedOutboxEntry(db, entry, result.outboxEntry);
  return persisted.ok ? { ok: true, receipt: result.receipt } : persisted;
}

export async function applyVerifiedReceiptToOutbox(db, env, session, opts) {
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, async () => {
    const err = await assertSessionActive(db, session, opts.nowUtcMs, opts.unlockWindowMs);
    if (err) return { ok: false, reason: err };
    const entry = await readOwnedOutboxEntry(db, session, opts.operationId);
    if (!entry) return { ok: false, reason: "outbox_entry_not_accessible" };
    return await verifyAndPersistOutboxReceipt(db, env, session, entry, opts);
  });
}

export async function markOutboxConflictReviewed(db, env, session, opts) {
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, async () => {
    const err = await assertSessionActive(db, session, opts.nowUtcMs, opts.unlockWindowMs);
    if (err) return { ok: false, reason: err };
    const entry = await readOwnedOutboxEntry(db, session, opts.operationId);
    if (!entry || entry.status !== "conflict" || !entry.syncReceiptId) return { ok: false, reason: "verified_conflict_required" };
    return await replaceUnchangedOutboxEntry(db, entry, { ...entry, conflictReviewed: true });
  });
}
// Passive validation advances only the anti-rollback clock, never the inactivity deadline.
export async function inspectOfflineSession(db, env, session, { nowUtcMs, unlockWindowMs = DEFAULT_UNLOCK_MS }) {
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, async () => {
    const err = await assertSessionActive(db, session, nowUtcMs, unlockWindowMs, false);
    return err ? { ok: false, reason: err } : { ok: true };
  });
}

// Counts and expiry information are scoped; the global write block is deliberate and exposes no foreign count.
function scopedOutboxStatus(entries, session, nowUtcMs) {
  const owned = entries.filter((entry) => ownsOutboxEntry(entry, session));
  const pending = owned.filter((entry) => entry.status === "pending");
  const conflicts = owned.filter((entry) => entry.status === "conflict");
  const ownedError = checkPendingOutboxTimestamps(owned, nowUtcMs);
  const globalError = checkPendingOutboxTimestamps(entries, nowUtcMs);
  return { ok: true, pendingCount: pending.length, conflictCount: conflicts.length,
    offlineWindowExpired: ownedError?.reason === "offline_window_expired_sync_required",
    newWritesBlocked: Boolean(globalError), bannerMessage: ownedError?.bannerMessage ?? (globalError ? "Offline writes unavailable until retained operations are resolved." : null) };
}

export async function inspectOfflineOutboxStatus(db, env, session, { nowUtcMs, unlockWindowMs = DEFAULT_UNLOCK_MS }) {
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, async () => {
    const err = await assertSessionActive(db, session, nowUtcMs, unlockWindowMs, false);
    if (err) return { ok: false, reason: err };
    const entries = await runIdbTx(db, ["sealed_outbox"], "readonly", (tx) => readAll(tx, "sealed_outbox"));
    if (!session.isUnlocked || !session.dek) return { ok: false, reason: "session_locked" };
    return scopedOutboxStatus(entries, session, nowUtcMs);
  });
}