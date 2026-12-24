// WP08 UI offline workspace adapter backed exclusively by core WP06 encrypted IndexedDB APIs (SS-STD-001 v1.0).
// Zero secondary IndexedDB stores; all operation metadata + payloads are encrypted inside sealed_outbox.
import {
  PARTITION_RECEPTION,
  openOfflineDatabase,
  provisionPartition,
  rehydrateOnlineAuth,
  unlockPartition,
  putEncryptedCacheEntry,
  enqueueEncryptedOutbox,
  decryptOutboxEntry,
  listOutboxEntries,
  applyVerifiedReceiptToOutbox,
  markOutboxConflictReviewed,
  runRetentionSweep
} from "./offlineEncryptedStore.js";
import { createCrossTabLockCoordinator } from "./offlineLockCoordinator.js";

const DECIMAL_UINT_PATTERN = /^(0|[1-9]\d*)$/;
const EMPTY_GUID = "00000000-0000-0000-0000-000000000000";

const state = {
  db: null,
  coordinator: null,
  session: null,
  dotNetRef: null,
  lastSweep: null,
  cachedCounts: { pendingCount: 0, conflictCount: 0 }
};

async function ensureDb() {
  state.db ??= await openOfflineDatabase(indexedDB);
}

function clearLocalSession(notifyDotNet) {
  state.session?.clear();
  state.session = null;
  state.cachedCounts = { pendingCount: 0, conflictCount: 0 };
  if (notifyDotNet && state.dotNetRef) {
    state.dotNetRef.invokeMethodAsync("OnExternalLockTriggeredAsync").catch(() => {});
  }
}

export async function initWorkspaceLock(dotNetRef, tabId) {
  await ensureDb();
  state.dotNetRef = dotNetRef;
  state.coordinator?.dispose();
  state.coordinator = createCrossTabLockCoordinator(window, tabId || `tab-${crypto.randomUUID()}`, () => clearLocalSession(true));
  return { ok: true };
}

function updateCountsFromEntries(entries) {
  state.cachedCounts = {
    pendingCount: entries.filter((e) => e.status === "pending").length,
    conflictCount: entries.filter((e) => e.status === "conflict").length
  };
}

async function refreshCountsInSession(nowUtcMs) {
  if (!state.session?.isUnlocked) return;
  const listed = await listOutboxEntries(state.db, window, state.session, { nowUtcMs });
  if (!listed.ok) { clearLocalSession(false); return; }
  updateCountsFromEntries(listed.entries);
}

async function openOrProvisionSession(opts) {
  if (typeof opts.deviceId !== "string" || opts.deviceId.length === 0) return { ok: false, reason: "device_id_required" };
  const base = { ...opts, partition: PARTITION_RECEPTION, lockCoordinator: state.coordinator };
  const rehydrated = await rehydrateOnlineAuth(state.db, window, base);
  if (rehydrated.unlocked) return { ok: true, session: rehydrated.session };
  if (rehydrated.reason !== "storage_evicted_or_missing") return { ok: false, reason: rehydrated.reason };
  try { return { ok: true, session: await provisionPartition(state.db, window, base) }; }
  catch (e) { return { ok: false, reason: e?.message ?? "provision_failed" }; }
}

async function finalizeUnlockedSession(session, nowUtcMs, offlineCopyPayload = null) {
  state.session = session;
  if (offlineCopyPayload) {
    await putEncryptedCacheEntry(state.db, window, state.session, { entryId: "offline_copy_snapshot", cachedUtcMs: nowUtcMs, payload: offlineCopyPayload, nowUtcMs });
  }
  state.lastSweep = await runRetentionSweep(state.db, window, nowUtcMs);
  await refreshCountsInSession(nowUtcMs);
  return { ok: true, reason: "ok", ...getWorkspaceSecurityState() };
}

export async function bootstrapOfflinePartition(opts) {
  await ensureDb();
  clearLocalSession(false);
  if (!state.coordinator) await initWorkspaceLock(state.dotNetRef, null);
  const res = await openOrProvisionSession(opts);
  if (!res.ok) return { ok: false, reason: res.reason };
  return await finalizeUnlockedSession(res.session, opts.nowUtcMs, opts.offlineCopyPayload);
}

export async function unlockOfflineWorkspace(opts) {
  await ensureDb();
  clearLocalSession(false);
  if (!state.coordinator) await initWorkspaceLock(state.dotNetRef, null);
  const res = await unlockPartition(state.db, window, { ...opts, partition: PARTITION_RECEPTION, lockCoordinator: state.coordinator });
  if (!res.unlocked) return { ok: false, reason: res.reason };
  return await finalizeUnlockedSession(res.session, opts.nowUtcMs);
}

function validateEnqueueInputs(opts) {
  if (!state.session?.isUnlocked) return "session_locked";
  if (opts.authorAccountId && opts.authorAccountId !== state.session.accountId) return "session_account_mismatch";
  if (opts.deviceId && opts.deviceId !== state.session.deviceId) return "session_device_mismatch";
  if (typeof opts.expectedRowVersion !== "string" || !DECIMAL_UINT_PATTERN.test(opts.expectedRowVersion)) return "invalid_row_version";
  if (!opts.operationType || !opts.resourceId || !opts.summaryLabel || !opts.payload || typeof opts.payload !== "object") return "invalid_outbox_envelope";
  return null;
}

export async function enqueueDurableOperation(opts) {
  await ensureDb();
  const err = validateEnqueueInputs(opts);
  if (err) return { ok: false, reason: err };
  const envelope = { schemaVersion: 1, operationType: opts.operationType, resourceId: opts.resourceId, summaryLabel: opts.summaryLabel, payload: opts.payload };
  const enq = await enqueueEncryptedOutbox(state.db, window, state.session, {
    operationId: opts.operationId, expectedRowVersion: opts.expectedRowVersion,
    createdUtcMs: opts.nowUtcMs, payload: envelope, nowUtcMs: opts.nowUtcMs
  });
  if (enq.ok) await refreshCountsInSession(opts.nowUtcMs);
  return enq.ok ? { ok: true, reason: "ok" } : enq;
}

function isValidSealedEnvelope(p) {
  return Boolean(p && typeof p === "object" && p.schemaVersion === 1
    && typeof p.operationType === "string" && p.operationType.length > 0
    && typeof p.resourceId === "string" && p.resourceId.length > 0
    && typeof p.summaryLabel === "string" && p.payload && typeof p.payload === "object");
}

function buildRecoveryRequiredView(entry) {
  return {
    operationId: entry.operationId, authorAccountId: entry.authorAccountId, deviceId: entry.deviceId,
    operationType: "legacy.unknown", resourceId: EMPTY_GUID, expectedRowVersion: String(entry.expectedRowVersion),
    summaryLabel: "Unrecognized legacy offline entry — recovery required", state: "recovery_required",
    conflictDetail: "Sealed record does not match current envelope schema; preserved for manual recovery.",
    serverRowVersion: entry.serverRowVersion, conflictReviewed: entry.conflictReviewed
  };
}

function buildConflictDetail(entry) {
  if (entry.status !== "conflict") return null;
  return entry.conflictReviewed ? "Verified signed server conflict (reviewed)." : "Verified signed server conflict; manual review required.";
}

async function mapOutboxEntryForUi(entry, nowUtcMs) {
  const dec = await decryptOutboxEntry(state.db, window, state.session, { operationId: entry.operationId, nowUtcMs });
  if (!dec.ok || !isValidSealedEnvelope(dec.payload)) return buildRecoveryRequiredView(entry);
  return {
    operationId: entry.operationId, authorAccountId: entry.authorAccountId, deviceId: entry.deviceId,
    operationType: dec.payload.operationType, resourceId: dec.payload.resourceId,
    expectedRowVersion: String(entry.expectedRowVersion), summaryLabel: dec.payload.summaryLabel,
    state: entry.status, conflictDetail: buildConflictDetail(entry),
    serverRowVersion: entry.serverRowVersion, conflictReviewed: entry.conflictReviewed
  };
}

export async function listDurableOperations(nowUtcMs = Date.now()) {
  await ensureDb();
  if (!state.session?.isUnlocked) return [];
  const listed = await listOutboxEntries(state.db, window, state.session, { nowUtcMs });
  if (!listed.ok) { clearLocalSession(false); return []; }
  updateCountsFromEntries(listed.entries);
  const visible = listed.entries.filter((e) => e.status !== "accepted");
  const views = [];
  for (const entry of visible) views.push(await mapOutboxEntryForUi(entry, nowUtcMs));
  return views;
}

export async function decryptDurableOperation(operationId, nowUtcMs) {
  await ensureDb();
  if (!state.session?.isUnlocked) return { ok: false, reason: "session_locked" };
  const dec = await decryptOutboxEntry(state.db, window, state.session, { operationId, nowUtcMs });
  if (!dec.ok) return dec;
  if (!isValidSealedEnvelope(dec.payload)) return { ok: false, reason: "recovery_required" };
  return {
    ok: true, authorAccountId: state.session.accountId, deviceId: dec.deviceId,
    operationType: dec.payload.operationType, resourceId: dec.payload.resourceId,
    expectedRowVersion: String(dec.expectedRowVersion), payload: dec.payload.payload
  };
}

export async function applyVerifiedReceiptToDurableOperation({ operationId, envelope, keyset, nowUtcMs }) {
  await ensureDb();
  if (!state.session?.isUnlocked) return { isValid: false, outcome: null, serverRowVersion: null, syncReceiptId: null, failureReason: "session_locked" };
  const res = await applyVerifiedReceiptToOutbox(state.db, window, state.session, { operationId, envelope, keyset, nowUtcMs });
  if (!res.ok) return { isValid: false, outcome: null, serverRowVersion: null, syncReceiptId: null, failureReason: res.reason };
  await refreshCountsInSession(nowUtcMs);
  return { isValid: true, outcome: res.receipt.outcome, serverRowVersion: res.receipt.server_row_version, syncReceiptId: res.receipt.sync_receipt_id, failureReason: null };
}

export async function markDurableConflictReviewed(operationId, nowUtcMs = Date.now()) {
  await ensureDb();
  if (!state.session?.isUnlocked) return false;
  const res = await markOutboxConflictReviewed(state.db, window, state.session, { operationId, nowUtcMs });
  if (res.ok) await refreshCountsInSession(nowUtcMs);
  return res.ok;
}

export async function lockWorkspaceNow() {
  clearLocalSession(false);
  if (!state.coordinator) return false;
  await state.coordinator.lockNow();
  return true;
}

// Reads in-memory state only; background status polling must never extend idle timeout.
export function getWorkspaceSecurityState() {
  const unlocked = Boolean(state.session?.isUnlocked);
  return {
    hasUnlockedSession: unlocked,
    pendingCount: unlocked ? state.cachedCounts.pendingCount : 0,
    conflictCount: unlocked ? state.cachedCounts.conflictCount : 0,
    offlineWindowExpired: unlocked && Boolean(state.lastSweep?.hasExpiredUnsyncedOutbox),
    newWritesBlocked: unlocked && Boolean(state.lastSweep?.newOfflineWritesBlocked),
    bannerMessage: unlocked ? (state.lastSweep?.bannerMessage ?? null) : null
  };
}
