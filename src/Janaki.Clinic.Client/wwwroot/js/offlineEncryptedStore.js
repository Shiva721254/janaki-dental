// WP06 Role-separated encrypted IndexedDB storage & durable offline outbox (SS-STD-001 v1.0).
import {
  MIN_PBKDF2_ITERATIONS,
  SALT_BYTES,
  toBase64,
  fromBase64,
  randomBytes,
  deriveKekFromPassphrase,
  generateDataKey,
  wrapDataKey,
  unwrapDataKey,
  encryptJsonPayload,
  decryptJsonPayload
} from "./offlineCrypto.js";

export const DB_NAME = "janaki-clinic-offline-v1";
export const DB_VERSION = 1;
export const PARTITION_RECEPTION = "reception_schedule";
export const PARTITION_CLINICAL = "clinical";
export const EXPIRED_OUTBOX_BANNER = "Sync Required — Offline Window Expired";

const HOUR_MS = 3600 * 1000;
const DAY_MS = 24 * HOUR_MS;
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

function putRecord(db, storeName, record) {
  const tx = db.transaction(storeName, "readwrite");
  return idbReq(tx.objectStore(storeName).put(record));
}

function getRecord(db, storeName, key) {
  const tx = db.transaction(storeName, "readonly");
  return idbReq(tx.objectStore(storeName).get(key));
}

function getAllRecords(db, storeName) {
  const tx = db.transaction(storeName, "readonly");
  return idbReq(tx.objectStore(storeName).getAll());
}

function deleteRecord(db, storeName, key) {
  const tx = db.transaction(storeName, "readwrite");
  return idbReq(tx.objectStore(storeName).delete(key));
}

export async function provisionPartition(db, cryptoObj, { accountId, roles, partition, passphrase, nowUtcMs, iterations = MIN_PBKDF2_ITERATIONS }) {
  assertRoleAllowsPartition(roles, partition);
  const salt = randomBytes(cryptoObj, SALT_BYTES);
  const kek = await deriveKekFromPassphrase(cryptoObj.subtle, passphrase, salt, iterations);
  const dek = await generateDataKey(cryptoObj.subtle);
  const wrapped = await wrapDataKey(cryptoObj, dek, kek);
  const record = buildPartitionRecord(accountId, partition, salt, iterations, wrapped, nowUtcMs);
  await putRecord(db, "key_partitions", record);
  return { partitionKey: record.partitionKey, dek: await unwrapDataKey(cryptoObj.subtle, wrapped.wrappedKeyB64, wrapped.ivB64, kek) };
}

function buildPartitionRecord(accountId, partition, salt, iterations, wrapped, nowUtcMs) {
  return {
    partitionKey: `${accountId}:${partition}`,
    accountId,
    partition,
    saltB64: toBase64(salt),
    iterations,
    ivB64: wrapped.ivB64,
    wrappedKeyB64: wrapped.wrappedKeyB64,
    lastOnlineAuthUtcMs: nowUtcMs,
    lastObservedUtcMs: nowUtcMs,
    failedUnlockCount: 0,
    hasWrappedCredential: true
  };
}

export async function unlockPartition(db, cryptoObj, { accountId, roles, partition, passphrase, nowUtcMs, unlockWindowMs = DEFAULT_UNLOCK_MS }) {
  assertRoleAllowsPartition(roles, partition);
  const limitMs = validateUnlockWindowMs(unlockWindowMs);
  const record = await getRecord(db, "key_partitions", `${accountId}:${partition}`);
  if (!record) return { unlocked: false, reason: "storage_evicted_or_missing" };
  const policyError = evaluatePartitionPolicy(record, nowUtcMs, limitMs);
  if (policyError) return { unlocked: false, reason: policyError };
  return await attemptUnwrap(db, cryptoObj, record, passphrase, nowUtcMs);
}

function evaluatePartitionPolicy(record, nowUtcMs, limitMs) {
  if (!record.hasWrappedCredential || record.failedUnlockCount >= MAX_FAILED_UNLOCKS) return "local_unlock_locked_out";
  const anchor = Math.max(record.lastOnlineAuthUtcMs, record.lastObservedUtcMs);
  if (anchor - nowUtcMs > ROLLBACK_TOLERANCE_MS) return "clock_rollback_detected";
  if (nowUtcMs - record.lastOnlineAuthUtcMs > limitMs) return "offline_window_expired";
  return null;
}

async function attemptUnwrap(db, cryptoObj, record, passphrase, nowUtcMs) {
  try {
    const kek = await deriveKekFromPassphrase(cryptoObj.subtle, passphrase, fromBase64(record.saltB64), record.iterations);
    const dek = await unwrapDataKey(cryptoObj.subtle, record.wrappedKeyB64, record.ivB64, kek);
    await putRecord(db, "key_partitions", { ...record, failedUnlockCount: 0, lastObservedUtcMs: Math.max(record.lastObservedUtcMs, nowUtcMs) });
    return { unlocked: true, reason: "ok", dek };
  } catch {
    return await recordFailedUnlock(db, record, nowUtcMs);
  }
}

async function recordFailedUnlock(db, record, nowUtcMs) {
  const nextCount = record.failedUnlockCount + 1;
  const lockedOut = nextCount >= MAX_FAILED_UNLOCKS;
  const updated = {
    ...record,
    failedUnlockCount: nextCount,
    lastObservedUtcMs: Math.max(record.lastObservedUtcMs, nowUtcMs),
    hasWrappedCredential: !lockedOut && record.hasWrappedCredential,
    wrappedKeyB64: lockedOut ? null : record.wrappedKeyB64
  };
  await putRecord(db, "key_partitions", updated);
  return { unlocked: false, reason: lockedOut ? "local_unlock_locked_out" : "invalid_local_credential" };
}

export async function putEncryptedCacheEntry(db, cryptoObj, dek, { entryId, partition, ownerAccountId, cachedUtcMs, payload }) {
  const aad = `${partition}|${ownerAccountId}|${entryId}`;
  const enc = await encryptJsonPayload(cryptoObj, dek, payload, aad);
  await putRecord(db, "read_cache", { entryId, partition, ownerAccountId, cachedUtcMs, ...enc });
}

export async function getDecryptedCacheEntry(db, subtle, dek, { entryId, partition, ownerAccountId }) {
  const rec = await getRecord(db, "read_cache", entryId);
  if (!rec || rec.partition !== partition || rec.ownerAccountId !== ownerAccountId) {
    return { ok: false, reason: "storage_evicted_or_missing" };
  }
  try {
    const payload = await decryptJsonPayload(subtle, dek, rec.ivB64, rec.ciphertextB64, `${partition}|${ownerAccountId}|${entryId}`);
    return { ok: true, payload };
  } catch {
    return { ok: false, reason: "storage_evicted_or_corrupted" };
  }
}

export async function enqueueEncryptedOutbox(db, cryptoObj, dek, { operationId, authorAccountId, partition, expectedRowVersion, createdUtcMs, payload }) {
  const aad = `${operationId}|${authorAccountId}|${partition}`;
  const enc = await encryptJsonPayload(cryptoObj, dek, payload, aad);
  const record = { operationId, authorAccountId, partition, expectedRowVersion, createdUtcMs, retryCount: 0, status: "pending", ...enc };
  await putRecord(db, "sealed_outbox", record);
  return record;
}

export async function decryptOutboxEntry(db, subtle, dek, { operationId, authorAccountId, partition }) {
  const rec = await getRecord(db, "sealed_outbox", operationId);
  if (!rec || rec.authorAccountId !== authorAccountId || rec.partition !== partition) {
    return { ok: false, reason: "outbox_entry_not_accessible" };
  }
  try {
    const payload = await decryptJsonPayload(subtle, dek, rec.ivB64, rec.ciphertextB64, `${operationId}|${authorAccountId}|${partition}`);
    return { ok: true, status: rec.status, expectedRowVersion: rec.expectedRowVersion, payload };
  } catch {
    return { ok: false, reason: "storage_evicted_or_corrupted" };
  }
}

export async function runRetentionSweep(db, nowUtcMs) {
  const cacheEntries = await getAllRecords(db, "read_cache");
  let purgedReadCacheCount = 0;
  for (const entry of cacheEntries) {
    if (nowUtcMs - entry.cachedUtcMs > RETENTION_MS) {
      await deleteRecord(db, "read_cache", entry.entryId);
      purgedReadCacheCount += 1;
    }
  }
  return await summarizeOutboxRetention(db, nowUtcMs, purgedReadCacheCount);
}

async function summarizeOutboxRetention(db, nowUtcMs, purgedReadCacheCount) {
  const outbox = await getAllRecords(db, "sealed_outbox");
  const unsynced = outbox.filter((e) => e.status !== "accepted");
  const hasExpiredUnsyncedOutbox = unsynced.some((e) => nowUtcMs - e.createdUtcMs > RETENTION_MS);
  return {
    purgedReadCacheCount,
    preservedUnsyncedOutboxCount: unsynced.length,
    hasExpiredUnsyncedOutbox,
    newOfflineWritesBlocked: hasExpiredUnsyncedOutbox,
    bannerMessage: hasExpiredUnsyncedOutbox ? EXPIRED_OUTBOX_BANNER : null
  };
}
