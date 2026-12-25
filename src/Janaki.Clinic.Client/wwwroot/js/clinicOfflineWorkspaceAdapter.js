// WP08 UI offline workspace adapter backed exclusively by core WP06 encrypted IndexedDB APIs (SS-STD-001 v1.0).
// Uses passive core APIs (inspectOfflineSession, inspectOfflineOutboxStatus, touchActivity: false) so polling never extends idle time.
import {
  PARTITION_RECEPTION,
  openOfflineDatabase,
  provisionPartition,
  rehydrateOnlineAuth,
  unlockPartition,
  putEncryptedCacheEntry,
  getDecryptedCacheEntry,
  enqueueEncryptedOutbox,
  decryptOutboxEntry,
  listOutboxEntries,
  applyVerifiedReceiptToOutbox,
  markOutboxConflictReviewed,
  inspectOfflineSession,
  inspectOfflineOutboxStatus,
  runRetentionSweep
} from "./offlineEncryptedStore.js";
import { createCrossTabLockCoordinator } from "./offlineLockCoordinator.js";

const DECIMAL_UINT_PATTERN = /^(0|[1-9]\d*)$/;
const EMPTY_GUID = "00000000-0000-0000-0000-000000000000";
const VALID_ROLES = new Set(["Receptionist", "Dentist", "DentalAssistant", "Administrator", "Owner"]);
const MAX_OFFLINE_AUTH_MS = 24 * 3600 * 1000;
const EMPTY_STATUS = { hasUnlockedSession: false, pendingCount: 0, conflictCount: 0, offlineWindowExpired: false, newWritesBlocked: false, bannerMessage: null };

const state = {
  db: null,
  coordinator: null,
  session: null,
  sessionSeq: 0,
  dotNetRef: null
};

async function ensureDb() {
  state.db ??= await openOfflineDatabase(indexedDB);
}

function scopedCacheKey(session) {
  return `offline_copy:${session.accountId}:${session.deviceId}:${session.partition}`;
}

function matchesCacheIdentity(payload, identity) {
  return payload !== null && typeof payload === "object"
    && typeof identity.accountId === "string" && identity.accountId.length > 0
    && typeof identity.deviceId === "string" && identity.deviceId.length > 0
    && payload.account_id === identity.accountId && payload.device_id === identity.deviceId;
}

function clearLocalSession(notifyDotNet) {
  state.sessionSeq += 1;
  state.session?.clear();
  state.session = null;
  if (notifyDotNet && state.dotNetRef) {
    state.dotNetRef.invokeMethodAsync("OnExternalLockTriggeredAsync").catch(() => {});
  }
}

function isSameLiveSession(session, seq) {
  if (!session || state.session !== session || state.sessionSeq !== seq || !session.isUnlocked || !session.dek) return false;
  if (!state.coordinator || !state.coordinator.verifyEpoch(session.accountId)) return false;
  return session.lockEpoch === state.coordinator.getObservedEpoch() && session.lockGeneration === state.coordinator.getObservedGeneration();
}

function captureSession() {
  const session = state.session;
  const seq = state.sessionSeq;
  if (!isSameLiveSession(session, seq)) {
    if (state.session) clearLocalSession(false);
    return null;
  }
  return { session, seq };
}

async function verifyPassiveSession(active, nowUtcMs) {
  if (!isSameLiveSession(active.session, active.seq)) { clearLocalSession(false); return false; }
  const check = await inspectOfflineSession(state.db, window, active.session, { nowUtcMs });
  if (!check.ok || !isSameLiveSession(active.session, active.seq)) { clearLocalSession(false); return false; }
  return true;
}

export async function initWorkspaceLock(dotNetRef, tabId) {
  await ensureDb();
  state.dotNetRef = dotNetRef;
  state.coordinator?.dispose();
  state.coordinator = createCrossTabLockCoordinator(window, tabId || `tab-${crypto.randomUUID()}`, () => clearLocalSession(true));
  return { ok: true };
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

async function cacheBootstrapCopy(session, payload, nowUtcMs) {
  if (!matchesCacheIdentity(payload, session)) return { ok: false, reason: "cache_identity_mismatch" };
  return await putEncryptedCacheEntry(state.db, window, session, { entryId: scopedCacheKey(session), cachedUtcMs: nowUtcMs, payload, nowUtcMs });
}

async function finalizeUnlockedSession(session, nowUtcMs, offlineCopyPayload = null) {
  state.sessionSeq += 1;
  const seq = state.sessionSeq;
  state.session = session;
  if (offlineCopyPayload) {
    const cached = await cacheBootstrapCopy(session, offlineCopyPayload, nowUtcMs);
    if (!cached.ok) { clearLocalSession(false); return cached; }
  }
  await runRetentionSweep(state.db, window, nowUtcMs);
  if (!isSameLiveSession(session, seq)) { clearLocalSession(false); return { ok: false, reason: "session_locked" }; }
  const status = await getWorkspaceSecurityState(nowUtcMs);
  return status.hasUnlockedSession ? { ok: true, reason: "ok", ...status } : { ok: false, reason: "session_locked" };
}

export async function bootstrapOfflinePartition(opts) {
  await ensureDb();
  clearLocalSession(false);
  if (opts.offlineCopyPayload != null && !matchesCacheIdentity(opts.offlineCopyPayload, opts))
    return { ok: false, reason: "cache_identity_mismatch" };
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

function validateVerifiedOfflineCopy(payload, session, nowUtcMs) {
  if (!matchesCacheIdentity(payload, session)) return "cache_identity_mismatch";
  if (!Array.isArray(payload.roles) || payload.roles.length === 0 || !payload.roles.every((r) => VALID_ROLES.has(r))) return "invalid_offline_roles";
  const authMs = Date.parse(payload.last_online_auth_utc);
  const expMs = Date.parse(payload.unlock_expires_utc);
  if (!Number.isFinite(authMs) || !Number.isFinite(expMs) || nowUtcMs >= expMs || nowUtcMs - authMs >= MAX_OFFLINE_AUTH_MS) return "offline_window_expired";
  return null;
}

async function failColdUnlock(session, reason) {
  session?.clear();
  clearLocalSession(false);
  if (state.coordinator) await state.coordinator.lockNow();
  return { ok: false, reason, accountId: null, deviceId: null, roles: [] };
}

async function verifyAndFinalizeColdSession(session, nowUtcMs) {
  const dec = await getDecryptedCacheEntry(state.db, window, session, { entryId: scopedCacheKey(session), nowUtcMs });
  const err = dec.ok ? validateVerifiedOfflineCopy(dec.payload, session, nowUtcMs) : (dec.reason ?? "offline_copy_missing");
  if (err) return failColdUnlock(session, err);
  const fin = await finalizeUnlockedSession(session, nowUtcMs);
  return fin.ok ? { ok: true, reason: "ok", accountId: dec.payload.account_id, deviceId: dec.payload.device_id, roles: dec.payload.roles } : failColdUnlock(session, fin.reason);
}

export async function unlockColdStartOfflineWorkspace({ accountId, passphrase, nowUtcMs = Date.now() }) {
  await ensureDb();
  clearLocalSession(false);
  if (typeof accountId !== "string" || accountId.length === 0 || typeof passphrase !== "string" || passphrase.length === 0) return failColdUnlock(null, "invalid_credentials");
  if (!state.coordinator) await initWorkspaceLock(state.dotNetRef, null);
  const res = await unlockPartition(state.db, window, { accountId, roles: ["Receptionist"], partition: PARTITION_RECEPTION, passphrase, nowUtcMs, lockCoordinator: state.coordinator });
  if (!res.unlocked) return failColdUnlock(null, res.reason);
  return await verifyAndFinalizeColdSession(res.session, nowUtcMs);
}

export async function readCachedOfflineCopy(nowUtcMs = Date.now()) {
  await ensureDb();
  const active = captureSession();
  if (!active) return { ok: false, reason: "session_locked", payload: null };
  const res = await getDecryptedCacheEntry(state.db, window, active.session, { entryId: scopedCacheKey(active.session), nowUtcMs });
  if (!isSameLiveSession(active.session, active.seq)) { clearLocalSession(false); return { ok: false, reason: "session_locked", payload: null }; }
  if (res.ok && !matchesCacheIdentity(res.payload, active.session)) {
    clearLocalSession(false);
    return { ok: false, reason: "cache_identity_mismatch", payload: null };
  }
  return res.ok ? { ok: true, reason: "ok", payload: res.payload } : { ok: false, reason: res.reason, payload: null };
}

export async function updateEncryptedOfflineCache(payload, nowUtcMs = Date.now()) {
  await ensureDb();
  const active = captureSession();
  if (!active) return { ok: false, reason: "session_locked" };
  if (!matchesCacheIdentity(payload, active.session)) return { ok: false, reason: "cache_identity_mismatch" };
  const res = await putEncryptedCacheEntry(state.db, window, active.session, { entryId: scopedCacheKey(active.session), cachedUtcMs: nowUtcMs, payload, nowUtcMs });
  if (!isSameLiveSession(active.session, active.seq)) { clearLocalSession(false); return { ok: false, reason: "session_locked" }; }
  return res.ok ? { ok: true, reason: "ok" } : res;
}

function validateEnqueueInputs(session, opts) {
  if (opts.authorAccountId && opts.authorAccountId !== session.accountId) return "session_account_mismatch";
  if (opts.deviceId && opts.deviceId !== session.deviceId) return "session_device_mismatch";
  if (typeof opts.expectedRowVersion !== "string" || !DECIMAL_UINT_PATTERN.test(opts.expectedRowVersion)) return "invalid_row_version";
  if (!opts.operationType || !opts.resourceId || !opts.summaryLabel || !opts.payload || typeof opts.payload !== "object") return "invalid_outbox_envelope";
  return null;
}

export async function enqueueDurableOperation(opts) {
  await ensureDb();
  const active = captureSession();
  if (!active) return { ok: false, reason: "session_locked" };
  const err = validateEnqueueInputs(active.session, opts);
  if (err) return { ok: false, reason: err };
  const envelope = { schemaVersion: 1, operationType: opts.operationType, resourceId: opts.resourceId, summaryLabel: opts.summaryLabel, payload: opts.payload };
  const enq = await enqueueEncryptedOutbox(state.db, window, active.session, { operationId: opts.operationId, expectedRowVersion: opts.expectedRowVersion, createdUtcMs: opts.nowUtcMs, payload: envelope, nowUtcMs: opts.nowUtcMs });
  if (!isSameLiveSession(active.session, active.seq)) { clearLocalSession(false); return { ok: false, reason: "session_locked" }; }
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
    summaryLabel: "Unrecognized legacy offline entry - recovery required", state: "recovery_required",
    conflictDetail: "Sealed record does not match current envelope schema; preserved for manual recovery.",
    serverRowVersion: entry.serverRowVersion, conflictReviewed: entry.conflictReviewed
  };
}

function buildConflictDetail(entry) {
  if (entry.status !== "conflict") return null;
  return entry.conflictReviewed ? "Verified signed server conflict (reviewed)." : "Verified signed server conflict; manual review required.";
}

function buildOutboxEntryView(entry, payload) {
  return {
    operationId: entry.operationId, authorAccountId: entry.authorAccountId, deviceId: entry.deviceId,
    operationType: payload.operationType, resourceId: payload.resourceId,
    expectedRowVersion: String(entry.expectedRowVersion), summaryLabel: payload.summaryLabel,
    state: entry.status, conflictDetail: buildConflictDetail(entry),
    serverRowVersion: entry.serverRowVersion, conflictReviewed: entry.conflictReviewed
  };
}

async function mapOutboxEntryForUi(active, entry, nowUtcMs) {
  if (!isSameLiveSession(active.session, active.seq)) return null;
  const dec = await decryptOutboxEntry(state.db, window, active.session, { operationId: entry.operationId, nowUtcMs, touchActivity: false });
  if (!isSameLiveSession(active.session, active.seq)) return null;
  if (!dec.ok) return dec.reason === "storage_evicted_or_corrupted" ? buildRecoveryRequiredView(entry) : null;
  if (!isValidSealedEnvelope(dec.payload)) return buildRecoveryRequiredView(entry);
  return buildOutboxEntryView(entry, dec.payload);
}

export async function listDurableOperations(nowUtcMs = Date.now()) {
  await ensureDb();
  const active = captureSession();
  if (!active) return [];
  const listed = await listOutboxEntries(state.db, window, active.session, { nowUtcMs, touchActivity: false });
  if (!listed.ok || !isSameLiveSession(active.session, active.seq)) { clearLocalSession(false); return []; }
  return await mapVisibleEntries(active, listed.entries, nowUtcMs);
}

async function mapVisibleEntries(active, entries, nowUtcMs) {
  const views = [];
  for (const entry of entries.filter((e) => e.status !== "accepted")) {
    const view = await mapOutboxEntryForUi(active, entry, nowUtcMs);
    if (!view || !isSameLiveSession(active.session, active.seq)) { clearLocalSession(false); return []; }
    views.push(view);
  }
  return (await verifyPassiveSession(active, nowUtcMs)) ? views : [];
}

export async function decryptDurableOperation(operationId, nowUtcMs = Date.now()) {
  await ensureDb();
  const active = captureSession();
  if (!active) return { ok: false, reason: "session_locked" };
  const dec = await decryptOutboxEntry(state.db, window, active.session, { operationId, nowUtcMs, touchActivity: false });
  if (!isSameLiveSession(active.session, active.seq)) { clearLocalSession(false); return { ok: false, reason: "session_locked" }; }
  if (!dec.ok) return dec;
  if (!isValidSealedEnvelope(dec.payload)) return { ok: false, reason: "recovery_required" };
  return { ok: true, authorAccountId: active.session.accountId, deviceId: dec.deviceId, operationType: dec.payload.operationType, resourceId: dec.payload.resourceId, expectedRowVersion: String(dec.expectedRowVersion), payload: dec.payload.payload };
}

export async function applyVerifiedReceiptToDurableOperation({ operationId, envelope, keyset, nowUtcMs }) {
  await ensureDb();
  const active = captureSession();
  if (!active) return { isValid: false, outcome: null, serverRowVersion: null, syncReceiptId: null, failureReason: "session_locked" };
  const res = await applyVerifiedReceiptToOutbox(state.db, window, active.session, { operationId, envelope, keyset, nowUtcMs });
  if (!isSameLiveSession(active.session, active.seq)) { clearLocalSession(false); return { isValid: false, outcome: null, serverRowVersion: null, syncReceiptId: null, failureReason: "session_locked" }; }
  if (!res.ok) return { isValid: false, outcome: null, serverRowVersion: null, syncReceiptId: null, failureReason: res.reason };
  return { isValid: true, outcome: res.receipt.outcome, serverRowVersion: res.receipt.server_row_version, syncReceiptId: res.receipt.sync_receipt_id, failureReason: null };
}

export async function markDurableConflictReviewed(operationId, nowUtcMs = Date.now()) {
  await ensureDb();
  const active = captureSession();
  if (!active) return false;
  const res = await markOutboxConflictReviewed(state.db, window, active.session, { operationId, nowUtcMs });
  if (!isSameLiveSession(active.session, active.seq)) { clearLocalSession(false); return false; }
  return res.ok;
}

export async function lockWorkspaceNow() {
  clearLocalSession(false);
  if (!state.coordinator) return false;
  await state.coordinator.lockNow();
  return true;
}

// Passive status check backed by core inspectOfflineOutboxStatus: never extends inactivity, clears expired/invalidated state.
export async function getWorkspaceSecurityState(nowUtcMs = Date.now()) {
  await ensureDb();
  const active = captureSession();
  if (!active) return { ...EMPTY_STATUS };
  const status = await inspectOfflineOutboxStatus(state.db, window, active.session, { nowUtcMs });
  if (!status.ok || !isSameLiveSession(active.session, active.seq)) { clearLocalSession(false); return { ...EMPTY_STATUS }; }
  return { hasUnlockedSession: true, pendingCount: status.pendingCount, conflictCount: status.conflictCount, offlineWindowExpired: status.offlineWindowExpired, newWritesBlocked: status.newWritesBlocked, bannerMessage: status.bannerMessage };
}
