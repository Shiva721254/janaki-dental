// WP08 UI-specific offline workspace adapter wiring Blazor WASM to accepted WP06 JS security APIs (SS-STD-001 v1.0).
// Stores ONLY non-sensitive operation index metadata in janaki-clinic-ui-sync-index-v1 (zero PII, zero keys, zero plaintext payloads).
import {
  PARTITION_RECEPTION,
  openOfflineDatabase,
  provisionPartition,
  rehydrateOnlineAuth,
  unlockPartition,
  putEncryptedCacheEntry,
  enqueueEncryptedOutbox,
  decryptOutboxEntry,
  runRetentionSweep
} from "./offlineEncryptedStore.js";
import { createCrossTabLockCoordinator } from "./offlineLockCoordinator.js";
import { applyReceiptToOutboxEntry } from "./offlineReceiptVerifier.js";

const INDEX_DB_NAME = "janaki-clinic-ui-sync-index-v1";
const INDEX_STORE = "outbox_index";

const state = {
  db: null,
  indexDb: null,
  coordinator: null,
  session: null,
  dotNetRef: null,
  lastSweep: null
};

function idbReq(req) {
  return new Promise((resolve, reject) => {
    req.onsuccess = () => resolve(req.result);
    req.onerror = () => reject(req.error ?? new Error("index_db_error"));
  });
}

function openIndexDb() {
  return new Promise((resolve, reject) => {
    const req = indexedDB.open(INDEX_DB_NAME, 1);
    req.onupgradeneeded = () => {
      if (!req.result.objectStoreNames.contains(INDEX_STORE)) {
        req.result.createObjectStore(INDEX_STORE, { keyPath: "operationId" });
      }
    };
    req.onsuccess = () => resolve(req.result);
    req.onerror = () => reject(req.error ?? new Error("index_db_open_failed"));
  });
}

async function ensureDatabases() {
  state.db ??= await openOfflineDatabase(indexedDB);
  state.indexDb ??= await openIndexDb();
}

function clearLocalSession(notifyDotNet) {
  state.session?.clear();
  state.session = null;
  if (notifyDotNet && state.dotNetRef) {
    state.dotNetRef.invokeMethodAsync("OnExternalLockTriggeredAsync").catch(() => {});
  }
}

export async function initWorkspaceLock(dotNetRef, tabId) {
  await ensureDatabases();
  state.dotNetRef = dotNetRef;
  state.coordinator?.dispose();
  state.coordinator = createCrossTabLockCoordinator(window, tabId || `tab-${crypto.randomUUID()}`, () => clearLocalSession(true));
  return { ok: true };
}

async function openOrProvisionSession(opts) {
  const base = { ...opts, partition: PARTITION_RECEPTION, lockCoordinator: state.coordinator };
  const rehydrated = await rehydrateOnlineAuth(state.db, window, base);
  if (rehydrated.unlocked) return { ok: true, session: rehydrated.session };
  if (rehydrated.reason !== "storage_evicted_or_missing") return { ok: false, reason: rehydrated.reason };
  try {
    const session = await provisionPartition(state.db, window, base);
    return { ok: true, session };
  } catch (e) {
    return { ok: false, reason: e?.message ?? "provision_failed" };
  }
}

export async function bootstrapOfflinePartition(opts) {
  await ensureDatabases();
  if (!state.coordinator) await initWorkspaceLock(state.dotNetRef, null);
  const res = await openOrProvisionSession(opts);
  if (!res.ok) return { ok: false, reason: res.reason };
  state.session = res.session;
  if (opts.offlineCopyPayload) {
    await putEncryptedCacheEntry(state.db, window, state.session, { entryId: "offline_copy_snapshot", cachedUtcMs: opts.nowUtcMs, payload: opts.offlineCopyPayload, nowUtcMs: opts.nowUtcMs });
  }
  state.lastSweep = await runRetentionSweep(state.db, window, opts.nowUtcMs);
  return { ok: true, reason: "ok", ...(await getWorkspaceSecurityState()) };
}

export async function unlockOfflineWorkspace(opts) {
  await ensureDatabases();
  if (!state.coordinator) await initWorkspaceLock(state.dotNetRef, null);
  const res = await unlockPartition(state.db, window, { ...opts, partition: PARTITION_RECEPTION, lockCoordinator: state.coordinator });
  if (!res.unlocked) return { ok: false, reason: res.reason };
  state.session = res.session;
  state.lastSweep = await runRetentionSweep(state.db, window, opts.nowUtcMs);
  return { ok: true, reason: "ok", ...(await getWorkspaceSecurityState()) };
}

function writeIndexEntry(entry) {
  return new Promise((resolve, reject) => {
    const tx = state.indexDb.transaction([INDEX_STORE], "readwrite");
    tx.objectStore(INDEX_STORE).put(entry);
    tx.oncomplete = () => resolve();
    tx.onerror = () => reject(tx.error ?? new Error("index_write_failed"));
  });
}

function readAllIndexEntries() {
  const tx = state.indexDb.transaction([INDEX_STORE], "readonly");
  return idbReq(tx.objectStore(INDEX_STORE).getAll());
}

function readIndexEntry(operationId) {
  const tx = state.indexDb.transaction([INDEX_STORE], "readonly");
  return idbReq(tx.objectStore(INDEX_STORE).get(operationId));
}

function buildIndexMetadata(opts) {
  return {
    operationId: opts.operationId, authorAccountId: opts.authorAccountId, deviceId: opts.deviceId,
    operationType: opts.operationType, resourceId: opts.resourceId,
    expectedRowVersion: String(opts.expectedRowVersion), summaryLabel: opts.summaryLabel,
    state: "pending", conflictDetail: null, serverRowVersion: null
  };
}

export async function enqueueDurableOperation(opts) {
  await ensureDatabases();
  if (!state.session?.isUnlocked) return { ok: false, reason: "session_locked" };
  const enq = await enqueueEncryptedOutbox(state.db, window, state.session, {
    operationId: opts.operationId, expectedRowVersion: opts.expectedRowVersion,
    createdUtcMs: opts.nowUtcMs, payload: opts.payload, nowUtcMs: opts.nowUtcMs
  });
  if (!enq.ok) return enq;
  await writeIndexEntry(buildIndexMetadata(opts));
  return { ok: true, reason: "ok" };
}

export async function listDurableOperations() {
  await ensureDatabases();
  const entries = await readAllIndexEntries();
  return entries.filter((e) => e.state !== "accepted");
}

export async function decryptDurableOperation(operationId, nowUtcMs) {
  await ensureDatabases();
  if (!state.session?.isUnlocked) return { ok: false, reason: "session_locked" };
  const meta = await readIndexEntry(operationId);
  if (!meta) return { ok: false, reason: "outbox_entry_not_found" };
  const dec = await decryptOutboxEntry(state.db, window, state.session, { operationId, nowUtcMs });
  if (!dec.ok) return dec;
  return { ok: true, meta, payload: dec.payload, deviceId: dec.deviceId, expectedRowVersion: String(dec.expectedRowVersion) };
}

export async function applyVerifiedReceiptToDurableOperation({ operationId, envelope, keyset, nowUtcMs }) {
  await ensureDatabases();
  const meta = await readIndexEntry(operationId);
  if (!meta) return { isValid: false, outcome: null, serverRowVersion: null, syncReceiptId: null, failureReason: "outbox_entry_not_found" };
  const outboxEntry = { operationId: meta.operationId, authorAccountId: meta.authorAccountId, deviceId: meta.deviceId, status: meta.state };
  const binding = { operationId: meta.operationId, actorAccountId: meta.authorAccountId, deviceId: meta.deviceId };
  const res = await applyReceiptToOutboxEntry(crypto.subtle, outboxEntry, envelope, keyset, binding, nowUtcMs);
  if (!res.ok) return { isValid: false, outcome: null, serverRowVersion: null, syncReceiptId: null, failureReason: res.reason };
  const detail = res.receipt.outcome === "conflict" ? "Verified signed server conflict; manual review required." : null;
  await writeIndexEntry({ ...meta, state: res.receipt.outcome, serverRowVersion: res.receipt.server_row_version, conflictDetail: detail });
  return { isValid: true, outcome: res.receipt.outcome, serverRowVersion: res.receipt.server_row_version, syncReceiptId: res.receipt.sync_receipt_id, failureReason: null };
}

export async function markDurableConflictReviewed(operationId) {
  await ensureDatabases();
  const meta = await readIndexEntry(operationId);
  if (!meta || meta.state !== "conflict") return false;
  await writeIndexEntry({ ...meta, state: "accepted", conflictDetail: "Reviewed" });
  return true;
}

export async function lockWorkspaceNow() {
  clearLocalSession(false);
  if (!state.coordinator) return false;
  await state.coordinator.lockNow();
  return true;
}

export async function getWorkspaceSecurityState() {
  await ensureDatabases();
  const entries = await readAllIndexEntries();
  return {
    hasUnlockedSession: Boolean(state.session?.isUnlocked),
    pendingCount: entries.filter((e) => e.state === "pending").length,
    conflictCount: entries.filter((e) => e.state === "conflict").length,
    offlineWindowExpired: Boolean(state.lastSweep?.hasExpiredUnsyncedOutbox),
    newWritesBlocked: Boolean(state.lastSweep?.newOfflineWritesBlocked),
    bannerMessage: state.lastSweep?.bannerMessage ?? null
  };
}
