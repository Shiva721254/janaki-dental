// WP06 Client-side cross-tab lock propagation & unified Web Locks coordinator (SS-STD-001 v1.0).
// Stores ONLY non-sensitive lock metadata in localStorage (zero keys, zero patient data).

export const CHANNEL_NAME = "janaki-clinic-lock";
export const OFFLINE_MUTEX_NAME = "janaki-offline-mutex";
export const EPOCH_KEY = "janaki.lock.epoch";
export const GENERATION_KEY = "janaki.lock.generation";
export const STATE_KEY = "janaki.lock.state";
export const ACCOUNT_KEY = "janaki.lock.activeAccountId";
export const LOCK_NOW_EVENT = "LOCK_NOW";
export const ACCOUNT_SWITCHED_EVENT = "ACCOUNT_SWITCHED";

const ALLOWED_STATES = new Set(["locked", "unlocked"]);
const UINT_PATTERN = /^\d+$/;
const GENERATION_PATTERN = /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i;

function isValidGeneration(generation) {
  return typeof generation === "string" && GENERATION_PATTERN.test(generation);
}

function decodeLockSnapshot(storage) {
  const rawEpoch = storage.getItem(EPOCH_KEY);
  const state = storage.getItem(STATE_KEY);
  const activeAccountId = storage.getItem(ACCOUNT_KEY) ?? null;
  const generation = storage.getItem(GENERATION_KEY);
  if (rawEpoch === null || !UINT_PATTERN.test(rawEpoch)) return { valid: false, reason: "corrupt_or_missing_epoch" };
  const epoch = Number.parseInt(rawEpoch, 10);
  if (!Number.isSafeInteger(epoch) || !ALLOWED_STATES.has(state) || !isValidGeneration(generation)) return { valid: false, reason: "corrupt_lock_metadata" };
  return { valid: true, epoch, generation, state, activeAccountId };
}

export function readStrictLockSnapshot(storage) {
  try {
    return decodeLockSnapshot(storage);
  } catch {
    return { valid: false, reason: "storage_error" };
  }
}

export function writeLockMetadata(storage, epoch, lockState, activeAccountId, generation) {
  if (!Number.isSafeInteger(epoch) || epoch < 0) throw new Error("invalid_lock_epoch");
  if (!ALLOWED_STATES.has(lockState)) throw new Error("invalid_lock_state");
  if (!isValidGeneration(generation)) throw new Error("invalid_lock_generation");
  storage.setItem(GENERATION_KEY, generation);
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

function createCoordinatorState(storage, onLockRequired) {
  const initSnap = readStrictLockSnapshot(storage);
  const state = { observedEpoch: initSnap.valid ? initSnap.epoch : 0, observedGeneration: initSnap.valid ? initSnap.generation : null, expectedAccountId: null };
  const notifyLock = (reason, epoch, accountId) => applyLockNotification(state, onLockRequired, reason, epoch, accountId);
  return { state, notifyLock };
}

function applyLockNotification(state, onLockRequired, reason, epoch, accountId) {
  if (Number.isSafeInteger(epoch) && epoch >= state.observedEpoch) state.observedEpoch = epoch;
  state.expectedAccountId = null;
  onLockRequired({ reason, epoch: state.observedEpoch, activeAccountId: accountId ?? null });
}

export function createCrossTabLockCoordinator(env, tabId, onLockRequired) {
  const storage = env.localStorage;
  const { state, notifyLock } = createCoordinatorState(storage, onLockRequired);
  const channel = createBroadcastChannelOrNull(env);
  const getCtx = () => ({ epoch: state.observedEpoch, generation: state.observedGeneration, accountId: state.expectedAccountId });
  const detach = attachListeners(env, channel, tabId, getCtx, notifyLock);
  return buildApi(env, storage, channel, tabId, state, notifyLock, detach);
}

function createBroadcastChannelOrNull(env) {
  if (typeof env.BroadcastChannel !== "function") return null;
  try {
    return new env.BroadcastChannel(CHANNEL_NAME);
  } catch {
    return null;
  }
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
  if (channel) {
    channel.removeEventListener("message", onMsg);
    channel.close?.();
  }
  env.removeEventListener("storage", onStorage);
  env.removeEventListener("focus", onFocus);
  env.document?.removeEventListener?.("visibilitychange", onFocus);
}

function handleChannelMessage(msg, tabId, notifyLock) {
  if (!msg || msg.sourceTabId === tabId) return;
  const epoch = Number(msg.lockEpoch);
  if (!Number.isSafeInteger(epoch) || epoch < 0) {
    notifyLock("corrupt_channel_message", 0, null);
    return;
  }
  if (msg.eventType === LOCK_NOW_EVENT || msg.eventType === ACCOUNT_SWITCHED_EVENT) {
    notifyLock(msg.eventType, epoch, msg.activeAccountId);
  }
}

function handleStorageEvent(ev, storage, getCtx, notifyLock) {
  if (!ev || (ev.key !== EPOCH_KEY && ev.key !== GENERATION_KEY && ev.key !== STATE_KEY && ev.key !== ACCOUNT_KEY && ev.key !== null)) return;
  verifyEpochStrict(storage, getCtx(), notifyLock);
}

function failEpochCheck(notifyLock, reason, epoch, activeAccountId) {
  notifyLock(reason, epoch, activeAccountId);
  return false;
}

function verifyEpochStrict(storage, ctx, notifyLock, overrideAccountId = undefined) {
  const snap = readStrictLockSnapshot(storage);
  if (!snap.valid) return failEpochCheck(notifyLock, snap.reason, ctx.epoch, null);
  const targetAccount = overrideAccountId !== undefined ? overrideAccountId : ctx.accountId;
  if (snap.generation !== ctx.generation) return failEpochCheck(notifyLock, "generation_mismatch", snap.epoch, snap.activeAccountId);
  if (snap.epoch !== ctx.epoch) return failEpochCheck(notifyLock, "epoch_mismatch", snap.epoch, snap.activeAccountId);
  if (snap.state !== "unlocked") return failEpochCheck(notifyLock, "state_locked", snap.epoch, snap.activeAccountId);
  if (targetAccount && snap.activeAccountId !== targetAccount) return failEpochCheck(notifyLock, "account_mismatch", snap.epoch, snap.activeAccountId);
  return true;
}

function buildLockTransitions(ctx) {
  return {
    broadcastLockedInMutex: (evType, acct) => commitLockMetadata(ctx, evType, acct),
    markUnlocked: (acct) => runWithWebLock(ctx.env.navigator, OFFLINE_MUTEX_NAME, () => syncUnlockedMetadata(ctx, acct)),
    lockNow: () => broadcastTransition(ctx, LOCK_NOW_EVENT, null),
    switchAccount: (nextAcct) => broadcastTransition(ctx, ACCOUNT_SWITCHED_EVENT, nextAcct),
    runExclusive: (fn) => runWithWebLock(ctx.env.navigator, OFFLINE_MUTEX_NAME, fn)
  };
}

function buildApi(env, storage, channel, tabId, state, notifyLock, detach) {
  const ctx = { env, storage, channel, tabId, state, notifyLock };
  return {
    getObservedEpoch: () => state.observedEpoch,
    getObservedGeneration: () => state.observedGeneration,
    verifyEpoch: (acct) => verifyEpochStrict(storage, { epoch: state.observedEpoch, generation: state.observedGeneration, accountId: acct ?? null }, notifyLock, acct),
    syncUnlockedState: (acct) => syncUnlockedMetadata(ctx, acct),
    ...buildLockTransitions(ctx),
    dispose: detach
  };
}

function selectGeneration(ctx, snapshot) {
  if (snapshot.valid) return snapshot.generation;
  const generation = ctx.env.crypto?.randomUUID?.();
  if (!isValidGeneration(generation)) throw new Error("lock_generation_unavailable");
  return generation;
}

function persistLockTransition(ctx, epoch, lockState, accountId, generation) {
  writeLockMetadata(ctx.storage, epoch, lockState, accountId, generation);
  ctx.state.observedEpoch = epoch;
  ctx.state.observedGeneration = generation;
  ctx.state.expectedAccountId = lockState === "unlocked" ? accountId : null;
}

function commitLockMetadata(ctx, eventType, activeAccountId) {
  ctx.notifyLock(eventType, ctx.state.observedEpoch, activeAccountId);
  const snap = readStrictLockSnapshot(ctx.storage);
  const baseEpoch = snap.valid ? Math.max(ctx.state.observedEpoch, snap.epoch) : ctx.state.observedEpoch;
  const nextEpoch = baseEpoch + 1;
  persistLockTransition(ctx, nextEpoch, "locked", activeAccountId, selectGeneration(ctx, snap));
  ctx.channel?.postMessage({ eventType, lockEpoch: nextEpoch, activeAccountId, sourceTabId: ctx.tabId });
  return nextEpoch;
}

function nextUnlockEpoch(snapshot, state, accountId) {
  const base = snapshot.valid ? Math.max(state.observedEpoch, snapshot.epoch) : state.observedEpoch;
  const sameAccount = snapshot.valid && snapshot.state === "unlocked" && snapshot.activeAccountId === accountId;
  return sameAccount && snapshot.epoch === base ? base : base + 1;
}

function isImplicitAccountSwitch(snapshot, accountId) {
  return snapshot.valid && snapshot.state === "unlocked" && snapshot.activeAccountId !== accountId;
}

function syncUnlockedMetadata(ctx, accountId) {
  const snap = readStrictLockSnapshot(ctx.storage);
  const epoch = nextUnlockEpoch(snap, ctx.state, accountId);
  const switched = isImplicitAccountSwitch(snap, accountId);
  if (switched) ctx.notifyLock(ACCOUNT_SWITCHED_EVENT, epoch, accountId);
  persistLockTransition(ctx, epoch, "unlocked", accountId, selectGeneration(ctx, snap));
  if (switched) ctx.channel?.postMessage({ eventType: ACCOUNT_SWITCHED_EVENT, lockEpoch: epoch, activeAccountId: accountId, sourceTabId: ctx.tabId });
  return epoch;
}

async function broadcastTransition(ctx, eventType, activeAccountId) {
  ctx.notifyLock(eventType, ctx.state.observedEpoch, activeAccountId);
  return await runWithWebLock(ctx.env.navigator, OFFLINE_MUTEX_NAME, () => commitLockMetadata(ctx, eventType, activeAccountId));
}

export async function broadcastBrowserLock() {
  const coordinator = createCrossTabLockCoordinator(window, window.crypto.randomUUID(), () => {});
  try {
    await coordinator.lockNow();
  } finally {
    coordinator.dispose();
  }
}
