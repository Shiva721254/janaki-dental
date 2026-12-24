import test from "node:test";
import assert from "node:assert/strict";
import {
  OFFLINE_MUTEX_NAME,
  EPOCH_KEY,
  STATE_KEY,
  ACCOUNT_KEY,
  LOCK_NOW_EVENT,
  ACCOUNT_SWITCHED_EVENT,
  readStrictLockSnapshot,
  writeLockMetadata,
  runWithWebLock,
  createCrossTabLockCoordinator
} from "../../../src/Janaki.Clinic.Client/wwwroot/js/offlineLockCoordinator.js";

function createFakeOrigin(options = { broadcastChannel: true, webLocks: true }) {
  const backing = new Map();
  const channels = new Set();
  const tabs = [];
  const lockQueues = new Map();

  const createStorage = (ownerTab) => ({
    getItem: (k) => (backing.has(k) ? backing.get(k) : null),
    setItem: (k, v) => {
      backing.set(k, String(v));
      tabs.filter((t) => t !== ownerTab).forEach((t) => t.emit("storage", { key: k, newValue: String(v) }));
    },
    removeItem: (k) => {
      backing.delete(k);
      tabs.filter((t) => t !== ownerTab).forEach((t) => t.emit("storage", { key: k, newValue: null }));
    }
  });

  const makeWebLocks = () => ({
    request: async (name, fn) => {
      const prev = lockQueues.get(name) ?? Promise.resolve();
      let release;
      const next = new Promise((r) => { release = r; });
      lockQueues.set(name, prev.then(() => next));
      await prev;
      try { return await fn(); }
      finally { release(); }
    }
  });

  const makeTab = () => {
    const listeners = new Map();
    const docListeners = new Map();
    const tab = {
      emit: (ev, payload) => (listeners.get(ev) ?? []).forEach((h) => h(payload)),
      emitDoc: (ev) => (docListeners.get(ev) ?? []).forEach((h) => h()),
      addEventListener: (ev, h) => listeners.set(ev, [...(listeners.get(ev) ?? []), h]),
      removeEventListener: (ev, h) => listeners.set(ev, (listeners.get(ev) ?? []).filter((x) => x !== h)),
      document: {
        addEventListener: (ev, h) => docListeners.set(ev, [...(docListeners.get(ev) ?? []), h]),
        removeEventListener: (ev, h) => docListeners.set(ev, (docListeners.get(ev) ?? []).filter((x) => x !== h))
      },
      navigator: options.webLocks ? { locks: makeWebLocks() } : {},
      BroadcastChannel: options.broadcastChannel
        ? class {
            constructor() { this.handlers = []; channels.add(this); }
            addEventListener(_, h) { this.handlers.push(h); }
            removeEventListener(_, h) { this.handlers = this.handlers.filter((x) => x !== h); }
            postMessage(data) { channels.forEach((c) => { if (c !== this) c.handlers.forEach((h) => h({ data })); }); }
            close() { channels.delete(this); }
          }
        : undefined
    };
    tab.localStorage = createStorage(tab);
    tabs.push(tab);
    return tab;
  };

  return { makeTab, backing };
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
  assert.deepEqual(Array.from(origin.backing.keys()).sort(), [ACCOUNT_KEY, EPOCH_KEY, STATE_KEY].sort());
  tabA.dispose();
  tabB.dispose();
});

test("Storage event fallback, regressed/corrupt epoch, account mismatch and storage errors fail closed", async () => {
  const origin = createFakeOrigin({ broadcastChannel: false, webLocks: true });
  const envA = origin.makeTab();
  const envB = origin.makeTab();
  const tabBEvents = [];
  const tabA = createCrossTabLockCoordinator(envA, "tab-a", () => {});
  const tabB = createCrossTabLockCoordinator(envB, "tab-b", (ev) => tabBEvents.push(ev));

  await tabA.markUnlocked("acc-1");
  await tabB.markUnlocked("acc-1");
  assert.equal(tabB.verifyEpoch("acc-1"), true);
  assert.equal(tabB.verifyEpoch("acc-wrong"), false);

  origin.backing.set(EPOCH_KEY, "0"); // regressed epoch
  assert.equal(tabB.verifyEpoch("acc-1"), false);
  origin.backing.set(EPOCH_KEY, "corrupt");
  assert.equal(readStrictLockSnapshot(envB.localStorage).valid, false);
  assert.equal(tabB.verifyEpoch("acc-1"), false);

  const throwingStorage = { getItem: () => { throw new Error("quota_denied"); } };
  assert.equal(readStrictLockSnapshot(throwingStorage).reason, "storage_error");
  tabA.dispose();
  tabB.dispose();
});

test("Web Locks uses single canonical mutex and fails closed when unavailable", async () => {
  const origin = createFakeOrigin({ broadcastChannel: true, webLocks: true });
  const env = origin.makeTab();
  const order = [];
  await Promise.all([
    runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, async () => { order.push("start-1"); await new Promise((r) => setTimeout(r, 15)); order.push("end-1"); }),
    runWithWebLock(env.navigator, OFFLINE_MUTEX_NAME, async () => { order.push("start-2"); order.push("end-2"); })
  ]);
  assert.deepEqual(order, ["start-1", "end-1", "start-2", "end-2"]);

  const noLocksTab = createCrossTabLockCoordinator(createFakeOrigin({ broadcastChannel: true, webLocks: false }).makeTab(), "no-locks", () => {});
  await assert.rejects(() => noLocksTab.lockNow(), /web_locks_unavailable/);
  await assert.rejects(() => noLocksTab.markUnlocked("acc-1"), /web_locks_unavailable/);
  noLocksTab.dispose();
});

test("writeLockMetadata rejects invalid lock states and negative epochs", () => {
  const storage = createFakeOrigin().makeTab().localStorage;
  assert.throws(() => writeLockMetadata(storage, -1, "locked", null), /invalid_lock_epoch/);
  assert.throws(() => writeLockMetadata(storage, 1, "plaintext-secret", null), /invalid_lock_state/);
});
