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
import { OFFLINE_MUTEX_NAME, runWithWebLock } from "./offlineLockCoordinator.js";

export const DB_NAME = "janaki-clinic-offline-v1";
export const DB_VERSION = 1;
export const PARTITION_RECEPTION = "reception_schedule";
export const PARTITION_CLINICAL = "clinical";
export const EXPIRED_OUTBOX_BANNER = "Sync Required — Offline Window Expired";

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

function runIdbTx(db, storeNames, mode, work) {
  return new Promise((resolve, reject) => {
    const tx = db.transaction(storeNames, mode);
    let result;
    tx.oncomplete = () => resolve(result);
    tx.onabort = () => reject(tx.error ?? new Error("indexeddb_transaction_aborted"));
    tx.onerror = () => reject(tx.error ?? new Error("indexeddb_transaction_failed"));
    Promise.resolve(work(tx)).then((r) => { result = r; }, (err) => { try { tx.abort(); } catch { /* ignore */ } reject(err); });
  });
}

function readAll(tx, storeName) { return idbReq(tx.objectStore(storeName).getAll()); }
function readOne(tx, storeName, key) { return idbReq(tx.objectStore(storeName).get(key)); }

export function createOfflineSession({ accountId, roles, partition, dek, lockCoordinator, nowUtcMs }) {
  const session = { accountId, roles, partition, dek, lockCoordinator, lastActivityUtcMs: nowUtcMs, isUnlocked: Boolean(dek) };
  session.clear = () => { session.dek = null; session.isUnlocked = false; };
  return session;
}

export async function provisionPartition(db, env, { accountId, roles, partition, passphrase, nowUtcMs, lockCoordinator, iterations = MIN_PBKDF2_ITERATIONS }) {
  assertRoleAllowsPartition(roles, partition);
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, async () => {
    await ensureNoUnsyncedOutboxForPartition(db, accountId, partition);
    const salt = randomBytes(env.crypto, SALT_BYTES);
    const kek = await deriveKekFromPassphrase(env.crypto.subtle, passphrase, salt, iterations);
    const { ivB64, wrappedKeyB64, dek } = await generateAndWrapDataKey(env.crypto, kek);
    const record = buildPartitionRecord(accountId, partition, salt, iterations, ivB64, wrappedKeyB64, nowUtcMs);
    await runIdbTx(db, ["key_partitions"], "readwrite", (tx) => idbReq(tx.objectStore("key_partitions").put(record)));
    if (lockCoordinator) lockCoordinator.syncUnlockedState(accountId);
    return createOfflineSession({ accountId, roles, partition, dek, lockCoordinator, nowUtcMs });
  });
}

export async function rotatePartitionPassphrase(db, env, { accountId, roles, partition, currentPassphrase, newPassphrase, nowUtcMs, lockCoordinator, iterations = MIN_PBKDF2_ITERATIONS }) {
  assertRoleAllowsPartition(roles, partition);
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, async () => {
    const record = await runIdbTx(db, ["key_partitions"], "readonly", (tx) => readOne(tx, "key_partitions", `${accountId}:${partition}`));
    if (!record || validatePartitionMetadata(record) || !record.hasWrappedCredential) throw new Error("rotation_requires_valid_partition");
    const oldKek = await deriveKekFromPassphrase(env.crypto.subtle, currentPassphrase, fromBase64(record.saltB64), record.iterations);
    const newSalt = randomBytes(env.crypto, SALT_BYTES);
    const newKek = await deriveKekFromPassphrase(env.crypto.subtle, newPassphrase, newSalt, iterations);
    const { ivB64, wrappedKeyB64, dek } = await rewrapDataKey(env.crypto, oldKek, newKek, record.wrappedKeyB64, record.ivB64);
    const next = { ...record, saltB64: toBase64(newSalt), iterations, ivB64, wrappedKeyB64, lastOnlineAuthUtcMs: nowUtcMs, lastObservedUtcMs: Math.max(record.lastObservedUtcMs, nowUtcMs), failedUnlockCount: 0, hasWrappedCredential: true };
    await runIdbTx(db, ["key_partitions"], "readwrite", (tx) => idbReq(tx.objectStore("key_partitions").put(next)));
    if (lockCoordinator) lockCoordinator.syncUnlockedState(accountId);
    return createOfflineSession({ accountId, roles, partition, dek, lockCoordinator, nowUtcMs });
  });
}

async function ensureNoUnsyncedOutboxForPartition(db, accountId, partition) {
  const hasUnsynced = await runIdbTx(db, ["sealed_outbox"], "readonly", async (tx) => {
    const rows = await readAll(tx, "sealed_outbox");
    return rows.some((r) => r.authorAccountId === accountId && r.partition === partition && r.status !== "accepted");
  });
  if (hasUnsynced) throw new Error("unsynced_outbox_exists_rekey_required");
}

function buildPartitionRecord(accountId, partition, salt, iterations, ivB64, wrappedKeyB64, nowUtcMs) {
  return {
    partitionKey: `${accountId}:${partition}`, accountId, partition,
    saltB64: toBase64(salt), iterations, ivB64, wrappedKeyB64,
    lastOnlineAuthUtcMs: nowUtcMs, lastObservedUtcMs: nowUtcMs,
    failedUnlockCount: 0, hasWrappedCredential: true
  };
}

export async function unlockPartition(db, env, { accountId, roles, partition, passphrase, nowUtcMs, lockCoordinator, unlockWindowMs = DEFAULT_UNLOCK_MS }) {
  assertRoleAllowsPartition(roles, partition);
  const limitMs = validateUnlockWindowMs(unlockWindowMs);
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, async () => {
    const record = await runIdbTx(db, ["key_partitions"], "readonly", (tx) => readOne(tx, "key_partitions", `${accountId}:${partition}`));
    if (!record) return { unlocked: false, reason: "storage_evicted_or_missing" };
    const policyError = evaluatePartitionPolicy(record, nowUtcMs, limitMs);
    if (policyError) return { unlocked: false, reason: policyError };
    return await attemptUnwrap(db, env, record, roles, passphrase, nowUtcMs, lockCoordinator);
  });
}

function validatePartitionMetadata(record) {
  if (!record || typeof record !== "object") return "corrupt_auth_metadata";
  const validNums = Number.isSafeInteger(record.lastOnlineAuthUtcMs) && record.lastOnlineAuthUtcMs > 0
    && Number.isSafeInteger(record.lastObservedUtcMs) && record.lastObservedUtcMs > 0
    && Number.isSafeInteger(record.failedUnlockCount) && record.failedUnlockCount >= 0
    && Number.isSafeInteger(record.iterations) && record.iterations >= MIN_PBKDF2_ITERATIONS;
  if (!validNums || typeof record.hasWrappedCredential !== "boolean") return "corrupt_auth_metadata";
  if (record.hasWrappedCredential && (!record.saltB64 || !record.ivB64 || !record.wrappedKeyB64)) return "corrupt_auth_metadata";
  return null;
}

function evaluatePartitionPolicy(record, nowUtcMs, limitMs) {
  const metaErr = validatePartitionMetadata(record);
  if (metaErr) return metaErr;
  if (!record.hasWrappedCredential || record.failedUnlockCount >= MAX_FAILED_UNLOCKS) return "local_unlock_locked_out";
  const anchor = Math.max(record.lastOnlineAuthUtcMs, record.lastObservedUtcMs);
  if (anchor - nowUtcMs > ROLLBACK_TOLERANCE_MS) return "clock_rollback_detected";
  if (nowUtcMs - record.lastOnlineAuthUtcMs > limitMs) return "offline_window_expired";
  return null;
}

async function attemptUnwrap(db, env, record, roles, passphrase, nowUtcMs, lockCoordinator) {
  try {
    const kek = await deriveKekFromPassphrase(env.crypto.subtle, passphrase, fromBase64(record.saltB64), record.iterations);
    const dek = await unwrapDataKey(env.crypto.subtle, record.wrappedKeyB64, record.ivB64, kek);
    const updated = { ...record, failedUnlockCount: 0, lastObservedUtcMs: Math.max(record.lastObservedUtcMs, nowUtcMs) };
    await runIdbTx(db, ["key_partitions"], "readwrite", (tx) => idbReq(tx.objectStore("key_partitions").put(updated)));
    if (lockCoordinator) lockCoordinator.syncUnlockedState(record.accountId);
    const session = createOfflineSession({ accountId: record.accountId, roles, partition: record.partition, dek, lockCoordinator, nowUtcMs });
    return { unlocked: true, reason: "ok", session };
  } catch { return await recordFailedUnlock(db, record, nowUtcMs); }
}

async function recordFailedUnlock(db, record, nowUtcMs) {
  const nextCount = record.failedUnlockCount + 1;
  const lockedOut = nextCount >= MAX_FAILED_UNLOCKS;
  const updated = {
    ...record, failedUnlockCount: nextCount, lastObservedUtcMs: Math.max(record.lastObservedUtcMs, nowUtcMs),
    hasWrappedCredential: !lockedOut && record.hasWrappedCredential, wrappedKeyB64: lockedOut ? null : record.wrappedKeyB64
  };
  await runIdbTx(db, ["key_partitions"], "readwrite", (tx) => idbReq(tx.objectStore("key_partitions").put(updated)));
  return { unlocked: false, reason: lockedOut ? "local_unlock_locked_out" : "invalid_local_credential" };
}

async function assertSessionActive(db, session, nowUtcMs, unlockWindowMs = DEFAULT_UNLOCK_MS) {
  if (!session || !session.isUnlocked || !session.dek) return "session_locked";
  if (session.lockCoordinator && !session.lockCoordinator.verifyEpoch(session.accountId)) { session.clear(); return "session_locked"; }
  if (nowUtcMs - session.lastActivityUtcMs >= IDLE_TIMEOUT_MS) { session.clear(); return "inactivity_timeout"; }
  const record = await runIdbTx(db, ["key_partitions"], "readonly", (tx) => readOne(tx, "key_partitions", `${session.accountId}:${session.partition}`));
  const policyErr = record ? evaluatePartitionPolicy(record, nowUtcMs, validateUnlockWindowMs(unlockWindowMs)) : "storage_evicted_or_missing";
  if (policyErr) { session.clear(); return policyErr; }
  session.lastActivityUtcMs = nowUtcMs;
  return null;
}

export async function putEncryptedCacheEntry(db, env, session, { entryId, cachedUtcMs, payload, nowUtcMs, unlockWindowMs = DEFAULT_UNLOCK_MS }) {
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, async () => {
    const err = await assertSessionActive(db, session, nowUtcMs, unlockWindowMs);
    if (err) return { ok: false, reason: err };
    const aad = `cache|${session.partition}|${session.accountId}|${entryId}|t${cachedUtcMs}`;
    const enc = await encryptJsonPayload(env.crypto, session.dek, payload, aad);
    await runIdbTx(db, ["read_cache"], "readwrite", (tx) => idbReq(tx.objectStore("read_cache").put({ entryId, partition: session.partition, ownerAccountId: session.accountId, cachedUtcMs, ...enc })));
    return { ok: true };
  });
}

export async function getDecryptedCacheEntry(db, env, session, { entryId, nowUtcMs, unlockWindowMs = DEFAULT_UNLOCK_MS }) {
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, async () => {
    const err = await assertSessionActive(db, session, nowUtcMs, unlockWindowMs);
    if (err) return { ok: false, reason: err };
    const rec = await runIdbTx(db, ["read_cache"], "readonly", (tx) => readOne(tx, "read_cache", entryId));
    if (!rec || rec.partition !== session.partition || rec.ownerAccountId !== session.accountId) return { ok: false, reason: "storage_evicted_or_missing" };
    return await tryDecryptRecord(env.crypto.subtle, session.dek, rec, `cache|${rec.partition}|${rec.ownerAccountId}|${rec.entryId}|t${rec.cachedUtcMs}`);
  });
}

export async function enqueueEncryptedOutbox(db, env, session, { operationId, expectedRowVersion, createdUtcMs, payload, nowUtcMs, unlockWindowMs = DEFAULT_UNLOCK_MS }) {
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, async () => {
    const err = await assertSessionActive(db, session, nowUtcMs, unlockWindowMs);
    if (err) return { ok: false, reason: err };
    const aad = `outbox|${operationId}|${session.accountId}|${session.partition}|v${expectedRowVersion}|t${createdUtcMs}`;
    const enc = await encryptJsonPayload(env.crypto, session.dek, payload, aad);
    const record = { operationId, authorAccountId: session.accountId, partition: session.partition, expectedRowVersion, createdUtcMs, retryCount: 0, status: "pending", ...enc };
    return await persistOutboxEntryAtomic(db, record, nowUtcMs);
  });
}

async function persistOutboxEntryAtomic(db, record, nowUtcMs) {
  try {
    return await runIdbTx(db, ["sealed_outbox"], "readwrite", async (tx) => {
      const existing = await readAll(tx, "sealed_outbox");
      if (existing.some((e) => e.status !== "accepted" && nowUtcMs - e.createdUtcMs > RETENTION_MS)) {
        return { ok: false, reason: "offline_window_expired_sync_required", bannerMessage: EXPIRED_OUTBOX_BANNER };
      }
      if (existing.some((e) => e.operationId === record.operationId)) return { ok: false, reason: "duplicate_operation_id" };
      await idbReq(tx.objectStore("sealed_outbox").add(record));
      return { ok: true, record };
    });
  } catch (e) { return { ok: false, reason: e?.name === "ConstraintError" ? "duplicate_operation_id" : "indexeddb_write_failed" }; }
}

export async function decryptOutboxEntry(db, env, session, { operationId, nowUtcMs, unlockWindowMs = DEFAULT_UNLOCK_MS }) {
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, async () => {
    const err = await assertSessionActive(db, session, nowUtcMs, unlockWindowMs);
    if (err) return { ok: false, reason: err };
    const rec = await runIdbTx(db, ["sealed_outbox"], "readonly", (tx) => readOne(tx, "sealed_outbox", operationId));
    if (!rec || rec.authorAccountId !== session.accountId || rec.partition !== session.partition) return { ok: false, reason: "outbox_entry_not_accessible" };
    const aad = `outbox|${rec.operationId}|${rec.authorAccountId}|${rec.partition}|v${rec.expectedRowVersion}|t${rec.createdUtcMs}`;
    const dec = await tryDecryptRecord(env.crypto.subtle, session.dek, rec, aad);
    return dec.ok ? { ok: true, status: rec.status, expectedRowVersion: rec.expectedRowVersion, payload: dec.payload } : dec;
  });
}

async function tryDecryptRecord(subtle, dek, rec, aad) {
  try { return { ok: true, payload: await decryptJsonPayload(subtle, dek, rec.ivB64, rec.ciphertextB64, aad) }; }
  catch { return { ok: false, reason: "storage_evicted_or_corrupted" }; }
}

export async function runRetentionSweep(db, env, nowUtcMs) {
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, async () => {
    return await runIdbTx(db, ["read_cache", "sealed_outbox"], "readwrite", async (tx) => {
      const purgedReadCacheCount = await purgeExpiredCacheInTx(tx, nowUtcMs);
      return await summarizeOutboxInTx(tx, nowUtcMs, purgedReadCacheCount);
    });
  });
}

async function purgeExpiredCacheInTx(tx, nowUtcMs) {
  const entries = await readAll(tx, "read_cache");
  let count = 0;
  for (const entry of entries) {
    if (nowUtcMs - entry.cachedUtcMs > RETENTION_MS) { await idbReq(tx.objectStore("read_cache").delete(entry.entryId)); count += 1; }
  }
  return count;
}

async function summarizeOutboxInTx(tx, nowUtcMs, purgedReadCacheCount) {
  const outbox = await readAll(tx, "sealed_outbox");
  const unsynced = outbox.filter((e) => e.status !== "accepted");
  const hasExpired = unsynced.some((e) => nowUtcMs - e.createdUtcMs > RETENTION_MS);
  return {
    purgedReadCacheCount, preservedUnsyncedOutboxCount: unsynced.length,
    hasExpiredUnsyncedOutbox: hasExpired, newOfflineWritesBlocked: hasExpired,
    bannerMessage: hasExpired ? EXPIRED_OUTBOX_BANNER : null
  };
}
