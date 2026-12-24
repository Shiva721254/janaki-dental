import test from "node:test";
import assert from "node:assert/strict";
import {
  OFFLINE_MUTEX_NAME,
  EPOCH_KEY,
  GENERATION_KEY,
  STATE_KEY,
  ACCOUNT_KEY,
  LOCK_NOW_EVENT,
  ACCOUNT_SWITCHED_EVENT,
  readStrictLockSnapshot,
  writeLockMetadata,
  runWithWebLock,
  createCrossTabLockCoordinator
} from "../../../src/Janaki.Clinic.Client/wwwroot/js/offlineLockCoordinator.js";

function notifyOtherTabs(tabs, ownerTab, key, newValue) {
  tabs.filter((t) => t !== ownerTab).forEach((t) => t.emit("storage", { key, newValue }));
}

function createOriginStorage(backing, tabs, ownerTab) {
  return {
    getItem: (k) => (backing.has(k) ? backing.get(k) : null),
    setItem: (k, v) => {
      backing.set(k, String(v));
      notifyOtherTabs(tabs, ownerTab, k, String(v));
    },
    removeItem: (k) => {
      backing.delete(k);
      notifyOtherTabs(tabs, ownerTab, k, null);
    }
  };
}

async function runQueuedLock(lockQueues, name, fn) {
  const prev = lockQueues.get(name) ?? Promise.resolve();
  let release;
  const next = new Promise((r) => { release = r; });
  lockQueues.set(name, prev.then(() => next));
  await prev;
  try {
    return await fn();
  } finally {
    release();
  }
}

class FakeBroadcastChannel {
  constructor(channels) {
    this.channels = channels;
    this.handlers = [];
    channels.add(this);
  }
  addEventListener(_, h) { this.handlers.push(h); }
  removeEventListener(_, h) { this.handlers = this.handlers.filter((x) => x !== h); }
  postMessage(data) {
    this.channels.forEach((c) => {
      if (c !== this) c.handlers.forEach((h) => h({ data }));
    });
  }
  close() { this.channels.delete(this); }
}

function createFakeBroadcastClass(channels) {
  return class extends FakeBroadcastChannel {
    constructor() { super(channels); }
  };
}

function createEventRegistry(map) {
  return {
    addEventListener: (ev, h) => map.set(ev, [...(map.get(ev) ?? []), h]),
    removeEventListener: (ev, h) => map.set(ev, (map.get(ev) ?? []).filter((x) => x !== h))
  };
}

function createFakeNavigator(origin, options) {
  if (!options.webLocks) return {};
  return { locks: { request: (n, fn) => runQueuedLock(origin.lockQueues, n, fn) } };
}

function createTabShape(origin, options, listeners) {
  return {
    emit: (ev, payload) => (listeners.get(ev) ?? []).forEach((h) => h(payload)),
    ...createEventRegistry(listeners),
    document: createEventRegistry(new Map()),
    navigator: createFakeNavigator(origin, options),
    crypto: globalThis.crypto,
    BroadcastChannel: options.broadcastChannel ? createFakeBroadcastClass(origin.channels) : undefined
  };
}

function createFakeTab(origin, options) {
  const tab = createTabShape(origin, options, new Map());
  tab.localStorage = createOriginStorage(origin.backing, origin.tabs, tab);
  origin.tabs.push(tab);
  return tab;
}

function createFakeOrigin(options = { broadcastChannel: true, webLocks: true }) {
  const origin = { backing: new Map(), channels: new Set(), tabs: [], lockQueues: new Map() };
  return { makeTab: () => createFakeTab(origin, options), backing: origin.backing };
}

test("BroadcastChannel propagates manual lock and account switch across tabs immediately", async () => {
  const origin = createFakeOrigin({ broadcastChannel: true, webLocks: true });
  const tabA = createCrossTabLockCoordinator(origin.makeTab(), "tab-a", () => {});
  const tabBEvents = [];
  const tabB = createCrossTabLockCoordinator(origin.makeTab(), "tab-b", (ev) => tabBEvents.push(ev));
  await tabA.markUnlocked("acc-1");
  await tabA.lockNow();
  await tabA.switchAccount("acc-2");
  assert.equal(tabBEvents.some((e) => e.reason === LOCK_NOW_EVENT), true);
  assert.equal(tabBEvents.some((e) => e.reason === ACCOUNT_SWITCHED_EVENT && e.activeAccountId === "acc-2"), true);
  assert.deepEqual(Array.from(origin.backing.keys()).sort(), [ACCOUNT_KEY, EPOCH_KEY, STATE_KEY, GENERATION_KEY].sort());
});

test("Storage event fallback, regressed/corrupt epoch and account mismatch fail closed", async () => {
  const origin = createFakeOrigin({ broadcastChannel: false, webLocks: true });
  const tabA = createCrossTabLockCoordinator(origin.makeTab(), "tab-a", () => {});
  const envB = origin.makeTab();
  const tabB = createCrossTabLockCoordinator(envB, "tab-b", () => {});
  await tabA.markUnlocked("acc-1");
  await tabB.markUnlocked("acc-1");
  assert.equal(tabB.verifyEpoch("acc-1"), true);
  assert.equal(tabB.verifyEpoch("acc-wrong"), false);
  origin.backing.set(EPOCH_KEY, "0");
  assert.equal(tabB.verifyEpoch("acc-1"), false);
});

test("Corrupt epoch and storage errors fail closed in readStrictLockSnapshot", () => {
  const origin = createFakeOrigin({ broadcastChannel: false, webLocks: true });
  const env = origin.makeTab();
  origin.backing.set(EPOCH_KEY, "corrupt");
  assert.equal(readStrictLockSnapshot(env.localStorage).valid, false);
  const throwingStorage = { getItem: () => { throw new Error("quota_denied"); } };
  assert.equal(readStrictLockSnapshot(throwingStorage).reason, "storage_error");
});

async function runSlowLockStep(order) {
  order.push("start-1");
  await new Promise((r) => setTimeout(r, 15));
  order.push("end-1");
}

test("Web Locks uses single canonical mutex and fails closed when unavailable", async () => {
  const env = createFakeOrigin({ broadcastChannel: true, webLocks: true }).makeTab();
  const order = [];
  await Promise.all([
    runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, () => runSlowLockStep(order)),
    runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, () => { order.push("start-2"); order.push("end-2"); })
  ]);
  assert.deepEqual(order, ["start-1", "end-1", "start-2", "end-2"]);
  const noLocksTab = createCrossTabLockCoordinator(createFakeOrigin({ broadcastChannel: true, webLocks: false }).makeTab(), "no-locks", () => {});
  await assert.rejects(() => noLocksTab.lockNow(), /web_locks_unavailable/);
  await assert.rejects(() => noLocksTab.markUnlocked("acc-1"), /web_locks_unavailable/);
});

test("writeLockMetadata rejects invalid lock states and negative epochs", () => {
  const storage = createFakeOrigin().makeTab().localStorage;
  assert.throws(() => writeLockMetadata(storage, -1, "locked", null), /invalid_lock_epoch/);
  assert.throws(() => writeLockMetadata(storage, 1, "plaintext-secret", null), /invalid_lock_state/);
});

test("Legacy or malformed generation metadata cannot authorize an existing session", async () => {
  const origin = createFakeOrigin({ broadcastChannel: false, webLocks: true });
  const coord = createCrossTabLockCoordinator(origin.makeTab(), "legacy", () => {});
  await coord.markUnlocked("acc-1");
  origin.backing.delete(GENERATION_KEY);
  assert.equal(readStrictLockSnapshot(origin.makeTab().localStorage).reason, "corrupt_lock_metadata");
  assert.equal(coord.verifyEpoch("acc-1"), false);
  origin.backing.set(GENERATION_KEY, "invalid");
  assert.equal(coord.verifyEpoch("acc-1"), false);
});

test("Lock metadata reconstruction fails closed when secure generation creation is unavailable", async () => {
  const env = createFakeOrigin().makeTab();
  env.crypto = undefined;
  const coord = createCrossTabLockCoordinator(env, "no-crypto", () => {});
  await assert.rejects(() => coord.markUnlocked("acc-1"), /lock_generation_unavailable/);
  assert.equal(readStrictLockSnapshot(env.localStorage).valid, false);
});
