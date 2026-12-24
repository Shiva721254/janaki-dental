// WP06 Client-side cross-tab lock propagation & unified Web Locks coordinator (SS-STD-001 v1.0).
// Stores ONLY non-sensitive lock metadata in localStorage (zero keys, zero patient data).

export const CHANNEL_NAME = "janaki-clinic-lock";
export const OFFLINE_MUTEX_NAME = "janaki-offline-mutex";
export const EPOCH_KEY = "janaki.lock.epoch";
export const STATE_KEY = "janaki.lock.state";
export const ACCOUNT_KEY = "janaki.lock.activeAccountId";
export const LOCK_NOW_EVENT = "LOCK_NOW";
export const ACCOUNT_SWITCHED_EVENT = "ACCOUNT_SWITCHED";

const ALLOWED_STATES = new Set(["locked", "unlocked"]);
const UINT_PATTERN = /^\d+$/;

export function readStrictLockSnapshot(storage) {
  try {
    const rawEpoch = storage.getItem(EPOCH_KEY);
    const state = storage.getItem(STATE_KEY);
    const activeAccountId = storage.getItem(ACCOUNT_KEY) ?? null;
    if (rawEpoch === null || !UINT_PATTERN.test(rawEpoch)) return { valid: false, reason: "corrupt_or_missing_epoch" };
    const epoch = Number.parseInt(rawEpoch, 10);
    if (!Number.isSafeInteger(epoch) || !ALLOWED_STATES.has(state)) return { valid: false, reason: "corrupt_lock_metadata" };
    return { valid: true, epoch, state, activeAccountId };
  } catch { return { valid: false, reason: "storage_error" }; }
}

export function writeLockMetadata(storage, epoch, lockState, activeAccountId) {
  if (!Number.isSafeInteger(epoch) || epoch < 0) throw new Error("invalid_lock_epoch");
  if (!ALLOWED_STATES.has(lockState)) throw new Error("invalid_lock_state");
  storage.setItem(EPOCH_KEY, String(epoch));
  storage.setItem(STATE_KEY, lockState);
  if (activeAccountId) storage.setItem(ACCOUNT_KEY, String(activeAccountId));
  else storage.removeItem(ACCOUNT_KEY);
}

export async function runWithWebLock(nav, lockName, callback) {
  if (!nav?.locks || typeof nav.locks.request !== "function") throw new Error("web_locks_unavailable");
  if (!lockName || typeof callback !== "function") throw new Error("invalid_web_lock_arguments");
  return await nav.locks.request(lockName, async () => await callback());
}

export function createCrossTabLockCoordinator(env, tabId, onLockRequired) {
  const storage = env.localStorage;
  const initSnap = readStrictLockSnapshot(storage);
  let observedEpoch = initSnap.valid ? initSnap.epoch : 0;
  let expectedAccountId = null;
  const channel = createBroadcastChannelOrNull(env);
  const notifyLock = (reason, epoch, accountId) => {
    if (Number.isSafeInteger(epoch) && epoch >= observedEpoch) observedEpoch = epoch;
    expectedAccountId = null;
    onLockRequired({ reason, epoch: observedEpoch, activeAccountId: accountId ?? null });
  };
  const detach = attachListeners(env, channel, tabId, () => ({ epoch: observedEpoch, accountId: expectedAccountId }), notifyLock);
  return buildApi(env, storage, channel, tabId, () => observedEpoch, (e, a) => { observedEpoch = e; expectedAccountId = a; }, notifyLock, detach);
}

function createBroadcastChannelOrNull(env) {
  if (typeof env.BroadcastChannel !== "function") return null;
  try { return new env.BroadcastChannel(CHANNEL_NAME); }
  catch { return null; }
}

function attachListeners(env, channel, tabId, getCtx, notifyLock) {
  const onMsg = (ev) => handleChannelMessage(ev?.data, tabId, notifyLock);
  const onStorage = (ev) => handleStorageEvent(ev, env.localStorage, getCtx, notifyLock);
  const onFocus = () => verifyEpochStrict(env.localStorage, getCtx(), notifyLock);
  if (channel) channel.addEventListener("message", onMsg);
  env.addEventListener("storage", onStorage);
  env.addEventListener("focus", onFocus);
  env.document?.addEventListener?.("visibilitychange", onFocus);
  return () => detachListeners(env, channel, onMsg, onStorage, onFocus);
}

function detachListeners(env, channel, onMsg, onStorage, onFocus) {
  if (channel) { channel.removeEventListener("message", onMsg); channel.close?.(); }
  env.removeEventListener("storage", onStorage);
  env.removeEventListener("focus", onFocus);
  env.document?.removeEventListener?.("visibilitychange", onFocus);
}

function handleChannelMessage(msg, tabId, notifyLock) {
  if (!msg || msg.sourceTabId === tabId) return;
  const epoch = Number(msg.lockEpoch);
  if (!Number.isSafeInteger(epoch) || epoch < 0) { notifyLock("corrupt_channel_message", 0, null); return; }
  if (msg.eventType === LOCK_NOW_EVENT || msg.eventType === ACCOUNT_SWITCHED_EVENT) {
    notifyLock(msg.eventType, epoch, msg.activeAccountId);
  }
}

function handleStorageEvent(ev, storage, getCtx, notifyLock) {
  if (!ev || (ev.key !== EPOCH_KEY && ev.key !== STATE_KEY && ev.key !== ACCOUNT_KEY && ev.key !== null)) return;
  verifyEpochStrict(storage, getCtx(), notifyLock);
}

function verifyEpochStrict(storage, ctx, notifyLock, overrideAccountId = undefined) {
  const snap = readStrictLockSnapshot(storage);
  if (!snap.valid) { notifyLock(snap.reason, ctx.epoch, null); return false; }
  const targetAccount = overrideAccountId !== undefined ? overrideAccountId : ctx.accountId;
  if (snap.epoch !== ctx.epoch) { notifyLock("epoch_mismatch", snap.epoch, snap.activeAccountId); return false; }
  if (snap.state !== "unlocked") { notifyLock("state_locked", snap.epoch, snap.activeAccountId); return false; }
  if (targetAccount && snap.activeAccountId !== targetAccount) { notifyLock("account_mismatch", snap.epoch, snap.activeAccountId); return false; }
  return true;
}

function buildApi(env, storage, channel, tabId, getEpoch, setCtx, notifyLock, detach) {
  return {
    getObservedEpoch: getEpoch,
    verifyEpoch: (acct) => verifyEpochStrict(storage, { epoch: getEpoch(), accountId: acct ?? null }, notifyLock, acct),
    syncUnlockedState: (acct) => syncUnlockedMetadata(storage, getEpoch, setCtx, acct),
    broadcastLockedInMutex: (eventType, activeAcct) => commitLockMetadata(storage, channel, tabId, eventType, activeAcct, getEpoch, setCtx, notifyLock),
    markUnlocked: (acct) => markUnlockedLocked(env, storage, getEpoch, setCtx, acct),
    lockNow: () => broadcastTransition(env, storage, channel, tabId, LOCK_NOW_EVENT, null, getEpoch, setCtx, notifyLock),
    switchAccount: (nextAcct) => broadcastTransition(env, storage, channel, tabId, ACCOUNT_SWITCHED_EVENT, nextAcct, getEpoch, setCtx, notifyLock),
    runExclusive: (fn) => runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, fn),
    dispose: detach
  };
}

function commitLockMetadata(storage, channel, tabId, eventType, activeAccountId, getEpoch, setCtx, notifyLock) {
  notifyLock(eventType, getEpoch(), activeAccountId);
  const snap = readStrictLockSnapshot(storage);
  const baseEpoch = snap.valid ? Math.max(getEpoch(), snap.epoch) : getEpoch();
  const nextEpoch = baseEpoch + 1;
  writeLockMetadata(storage, nextEpoch, "locked", activeAccountId);
  setCtx(nextEpoch, null);
  channel?.postMessage({ eventType, lockEpoch: nextEpoch, activeAccountId, sourceTabId: tabId });
  return nextEpoch;
}

function syncUnlockedMetadata(storage, getEpoch, setCtx, accountId) {
  const snap = readStrictLockSnapshot(storage);
  const epoch = snap.valid ? Math.max(getEpoch(), snap.epoch) : Math.max(getEpoch(), 1);
  writeLockMetadata(storage, epoch, "unlocked", accountId);
  setCtx(epoch, accountId);
  return epoch;
}

async function markUnlockedLocked(env, storage, getEpoch, setCtx, accountId) {
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, () => syncUnlockedMetadata(storage, getEpoch, setCtx, accountId));
}

async function broadcastTransition(env, storage, channel, tabId, eventType, activeAccountId, getEpoch, setCtx, notifyLock) {
  notifyLock(eventType, getEpoch(), activeAccountId);
  return await runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, () =>
    commitLockMetadata(storage, channel, tabId, eventType, activeAccountId, getEpoch, setCtx, notifyLock)
  );
}
