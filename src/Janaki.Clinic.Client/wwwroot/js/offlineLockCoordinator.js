// WP06 Client-side cross-tab lock propagation & Web Locks coordinator (SS-STD-001 v1.0).
// Stores ONLY non-sensitive lock metadata in localStorage (zero keys, zero patient data).

export const CHANNEL_NAME = "janaki-clinic-lock";
export const EPOCH_KEY = "janaki.lock.epoch";
export const STATE_KEY = "janaki.lock.state";
export const ACCOUNT_KEY = "janaki.lock.activeAccountId";
export const LOCK_NOW_EVENT = "LOCK_NOW";
export const ACCOUNT_SWITCHED_EVENT = "ACCOUNT_SWITCHED";

const ALLOWED_STATES = new Set(["locked", "unlocked"]);

export function readLockEpoch(storage) {
  const raw = storage?.getItem?.(EPOCH_KEY);
  const parsed = Number.parseInt(raw ?? "0", 10);
  return Number.isSafeInteger(parsed) && parsed >= 0 ? parsed : 0;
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
  if (!nav?.locks || typeof nav.locks.request !== "function") {
    throw new Error("web_locks_unavailable");
  }
  if (!lockName || typeof callback !== "function") {
    throw new Error("invalid_web_lock_arguments");
  }
  return await nav.locks.request(lockName, async () => await callback());
}

export function createCrossTabLockCoordinator(env, tabId, onLockRequired) {
  const storage = env.localStorage;
  let observedEpoch = readLockEpoch(storage);
  const channel = createBroadcastChannelOrNull(env);
  const notifyLock = (reason, epoch, accountId) => {
    observedEpoch = Math.max(observedEpoch, epoch);
    onLockRequired({ reason, epoch: observedEpoch, activeAccountId: accountId ?? null });
  };
  const detach = attachListeners(env, channel, tabId, () => observedEpoch, notifyLock);
  return buildCoordinatorApi(env, storage, channel, tabId, () => observedEpoch, (e) => { observedEpoch = e; }, notifyLock, detach);
}

function createBroadcastChannelOrNull(env) {
  if (typeof env.BroadcastChannel !== "function") return null;
  try { return new env.BroadcastChannel(CHANNEL_NAME); }
  catch { return null; }
}

function attachListeners(env, channel, tabId, getEpoch, notifyLock) {
  const onMsg = (ev) => handleChannelMessage(ev?.data, tabId, notifyLock);
  const onStorage = (ev) => handleStorageEvent(ev, env.localStorage, getEpoch, notifyLock);
  const onFocus = () => verifyEpoch(env.localStorage, getEpoch, notifyLock);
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
  if (!Number.isSafeInteger(epoch) || epoch < 0) return;
  if (msg.eventType === LOCK_NOW_EVENT || msg.eventType === ACCOUNT_SWITCHED_EVENT) {
    notifyLock(msg.eventType, epoch, msg.activeAccountId);
  }
}

function handleStorageEvent(ev, storage, getEpoch, notifyLock) {
  if (!ev || (ev.key !== EPOCH_KEY && ev.key !== STATE_KEY && ev.key !== ACCOUNT_KEY)) return;
  verifyEpoch(storage, getEpoch, notifyLock);
}

function verifyEpoch(storage, getEpoch, notifyLock) {
  const current = readLockEpoch(storage);
  const state = storage?.getItem?.(STATE_KEY);
  if (current > getEpoch() || state === "locked") {
    notifyLock("EPOCH_OR_STATE_LOCKED", current, storage?.getItem?.(ACCOUNT_KEY));
    return false;
  }
  return true;
}

function buildCoordinatorApi(env, storage, channel, tabId, getEpoch, setEpoch, notifyLock, detach) {
  return {
    getObservedEpoch: getEpoch,
    verifyEpoch: () => verifyEpoch(storage, getEpoch, notifyLock),
    lockNow: () => broadcastTransition(env, storage, channel, tabId, LOCK_NOW_EVENT, null, setEpoch),
    switchAccount: (nextAccountId) => broadcastTransition(env, storage, channel, tabId, ACCOUNT_SWITCHED_EVENT, nextAccountId, setEpoch),
    runExclusive: (lockName, fn) => runWithWebLock(env.navigator, lockName, fn),
    dispose: detach
  };
}

async function broadcastTransition(env, storage, channel, tabId, eventType, activeAccountId, setEpoch) {
  const apply = () => {
    const nextEpoch = readLockEpoch(storage) + 1;
    setEpoch(nextEpoch);
    writeLockMetadata(storage, nextEpoch, "locked", activeAccountId);
    channel?.postMessage({ eventType, lockEpoch: nextEpoch, activeAccountId, sourceTabId: tabId });
    return nextEpoch;
  };
  return env.navigator?.locks ? await runWithWebLock(env.navigator, "janaki-offline-lock", apply) : apply();
}
