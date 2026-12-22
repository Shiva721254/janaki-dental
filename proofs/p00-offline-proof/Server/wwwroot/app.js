// NON-PRODUCTION PROTOTYPE ONLY (P00-R01).
// Prototype authentication and recovery key handling are non-production;
// lockScreen() clears JS key references only (not guaranteed physical memory zeroization).
window.P00App = (() => {
  let dbVersion = 1;
  let activeUser = null;
  let unlockedDeks = {}; // { reception?: CryptoKey, clinical?: CryptoKey }
  let deviceId = localStorage.getItem('p00_device_id');
  if (!deviceId) {
    deviceId = 'dev-' + crypto.randomUUID().slice(0, 8);
    localStorage.setItem('p00_device_id', deviceId);
  }

  async function registerSw() {
    if (!('serviceWorker' in navigator)) return { supported: false };
    const reg = await navigator.serviceWorker.register('/sw.js');
    await navigator.serviceWorker.ready;
    return { supported: true, scope: reg.scope };
  }

  async function checkPersistence() {
    const already = navigator.storage?.persisted ? await navigator.storage.persisted() : false;
    const requested = navigator.storage?.persist ? await navigator.storage.persist() : false;
    const est = navigator.storage?.estimate ? await navigator.storage.estimate() : {};
    return { already, requested, usageBytes: est.usage ?? 0, quotaBytes: est.quota ?? 0 };
  }

  async function loginAndSync(username, password) {
    const t0 = performance.now();
    // Automatic user-switch protection: always clear prior session keys & UI state before login
    lockScreen();
    const res = await fetch('/api/v1/auth/login', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ username, password })
    });
    if (!res.ok) return { ok: false, status: res.status };
    activeUser = await res.json();

    const copyRes = await fetch('/api/v1/offline-copy', {
      headers: { 'X-Device-Id': deviceId }
    });
    if (!copyRes.ok) return { ok: false, status: copyRes.status };
    const copy = await copyRes.json();

    for (const part of copy.allowedParts) {
      if (!copy[part]) continue;
      let dek = await tryUnwrapOrCreateDek(part, username, password);
      unlockedDeks[part] = dek;
      const enc = await CryptoStore.encryptJson(dek, copy[part]);
      await CryptoStore.idbPut('partitions', { part, updatedUtc: copy.generatedUtc, ...enc }, dbVersion);
    }
    await CryptoStore.idbPut('meta', { key: 'lastServerContactUtc', value: new Date().toISOString() }, dbVersion);
    localStorage.setItem('p00_expected_synced', 'true');
    return {
      ok: true,
      deviceId,
      role: activeUser.role,
      allowedParts: copy.allowedParts,
      syncMs: Math.round(performance.now() - t0)
    };
  }

  async function tryUnwrapOrCreateDek(part, username, password) {
    try {
      const existing = await CryptoStore.unwrapDekForUser(part, username, password, dbVersion);
      if (existing) return existing;
    } catch { /* fall through */ }

    const recRes = await fetch(`/api/v1/recovery-key/${deviceId}/${part}`);
    let dek;
    if (recRes.ok) {
      const { wrappedKeyBase64 } = await recRes.json();
      dek = await CryptoStore.importDekBase64(wrappedKeyBase64);
    } else {
      dek = await CryptoStore.generatePartDek();
      const rawB64 = await CryptoStore.exportDekBase64(dek);
      await fetch('/api/v1/recovery-key', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ deviceId, part, wrappedKeyBase64: rawB64 })
      });
    }
    await CryptoStore.wrapDekForUser(dek, part, username, password, dbVersion);
    return dek;
  }

  function lockScreen() {
    unlockedDeks = {};
    activeUser = null;
    document.getElementById('view').textContent = 'LOCKED';
    return { locked: true, unlockedParts: Object.keys(unlockedDeks) };
  }

  async function unlockOffline(username, password, simulatedNowIso = null) {
    // Automatic user-switch protection: always clear prior in-memory key references before unlock
    lockScreen();
    const meta = await CryptoStore.idbGet('meta', 'lastServerContactUtc', dbVersion);
    if (meta) {
      const nowMs = simulatedNowIso ? Date.parse(simulatedNowIso) : Date.now();
      const ageDays = (nowMs - Date.parse(meta.value)) / (1000 * 60 * 60 * 24);
      if (ageDays > 7) return { ok: false, reason: 'offline_7_day_lock' };
    }
    const opened = [];
    for (const part of ['reception', 'clinical']) {
      try {
        const dek = await CryptoStore.unwrapDekForUser(part, username, password, dbVersion);
        if (dek) { unlockedDeks[part] = dek; opened.push(part); }
      } catch { /* wrong password or not authorized for this part */ }
    }
    if (opened.length === 0) return { ok: false, reason: 'invalid_secret_or_no_lock' };
    activeUser = { username };
    return { ok: true, openedParts: opened };
  }

  async function recoverWithServerKey(username, newPassword, part) {
    const res = await fetch(`/api/v1/recovery-key/${deviceId}/${part}`);
    if (!res.ok) return { ok: false, status: res.status };
    const { wrappedKeyBase64 } = await res.json();
    const dek = await CryptoStore.importDekBase64(wrappedKeyBase64);
    await CryptoStore.wrapDekForUser(dek, part, username, newPassword, dbVersion);
    unlockedDeks[part] = dek;
    return { ok: true, recoveredPart: part };
  }

  async function readPartition(part) {
    const t0 = performance.now();
    const dek = unlockedDeks[part];
    if (!dek) return { ok: false, reason: 'part_not_unlocked' };
    const rec = await CryptoStore.idbGet('partitions', part, dbVersion);
    if (!rec) return { ok: false, reason: 'part_missing' };
    const data = await CryptoStore.decryptJson(dek, rec);
    return { ok: true, readMs: Math.round(performance.now() - t0), data };
  }

  async function queueOutbox(part, endpoint, payload, operationId = crypto.randomUUID()) {
    const dek = unlockedDeks[part];
    if (!dek) return { ok: false, reason: 'part_not_unlocked' };
    const enc = await CryptoStore.encryptJson(dek, { endpoint, payload });
    await CryptoStore.idbPut('outbox', {
      operationId,
      part,
      state: 'pending',
      createdUtc: new Date().toISOString(),
      ...enc
    }, dbVersion);
    return { ok: true, operationId, state: 'pending' };
  }

  async function flushOutbox(opts = {}) {
    const entries = await CryptoStore.idbGetAll('outbox', dbVersion);
    const results = [];
    for (const entry of entries) {
      if (entry.state !== 'pending' && !opts.replaySent) continue;
      const dek = unlockedDeks[entry.part];
      if (!dek) continue;
      const { endpoint, payload } = await CryptoStore.decryptJson(dek, entry);
      const headers = { 'Content-Type': 'application/json', 'X-Client-Version': opts.clientVersion ?? '1.0' };
      if (opts.faultDropResponse) headers['X-Fault-Drop-Response'] = 'true';
      try {
        const res = await fetch(endpoint, { method: 'PUT', headers, body: JSON.stringify(payload) });
        const body = await res.json();
        const newState = res.status === 409 ? (body.state ?? 'conflict') : (res.ok ? 'accepted' : 'error');
        const encReceipt = await CryptoStore.encryptJson(dek, body);
        await CryptoStore.idbPut('outbox', {
          ...entry,
          state: newState,
          sentUtc: newState === 'accepted' ? new Date().toISOString() : entry.sentUtc,
          encryptedReceipt: encReceipt
        }, dbVersion);
        results.push({ operationId: entry.operationId, status: res.status, state: newState, receipt: body });
      } catch (err) {
        results.push({ operationId: entry.operationId, status: 0, state: 'pending_retry', error: String(err) });
      }
    }
    return results;
  }

  async function getOutboxSummary() {
    const entries = await CryptoStore.idbGetAll('outbox', dbVersion);
    return entries.map(e => ({ operationId: e.operationId, part: e.part, state: e.state }));
  }

  async function upgradeSchemaToV2() {
    dbVersion = 2;
    await CryptoStore.idbPut('schema_migrations', { version: 2, migratedUtc: new Date().toISOString() }, 2);
    const entries = await CryptoStore.idbGetAll('outbox', 2);
    return { dbVersion, preservedOutboxCount: entries.length };
  }

  async function inspectRawIndexedDbText() {
    const parts = await CryptoStore.idbGetAll('partitions', dbVersion);
    const outbox = await CryptoStore.idbGetAll('outbox', dbVersion);
    return JSON.stringify({ parts, outbox });
  }

  async function setLastServerContactUtc(iso) {
    await CryptoStore.idbPut('meta', { key: 'lastServerContactUtc', value: iso }, dbVersion);
  }

  async function checkEvictionStatus() {
    const expected = localStorage.getItem('p00_expected_synced') === 'true';
    const meta = await CryptoStore.idbGet('meta', 'lastServerContactUtc', dbVersion);
    const parts = await CryptoStore.idbGetAll('partitions', dbVersion);
    const evicted = expected && (!meta || parts.length === 0);
    return {
      evicted,
      warning: evicted ? 'Offline copy evicted by browser storage; online re-sync required.' : null
    };
  }

  async function simulateStorageEviction() {
    unlockedDeks = {};
    await new Promise((resolve, reject) => {
      const req = indexedDB.deleteDatabase('p00_janaki_offline');
      req.onsuccess = () => resolve();
      req.onerror = () => reject(req.error);
      req.onblocked = () => resolve();
    });
    return checkEvictionStatus();
  }

  async function activateSwUpdate() {
    const reg = await navigator.serviceWorker.getRegistration();
    if (!reg) return { ok: false, reason: 'no_registration' };
    await reg.update();
    for (let i = 0; i < 40; i++) {
      const keys = await caches.keys();
      if (keys.includes('p00-proof-cache-v2') && !keys.includes('p00-proof-cache-v1')) {
        return { ok: true, caches: keys, state: reg.active?.state };
      }
      await new Promise(r => setTimeout(r, 100));
    }
    return { ok: false, caches: await caches.keys(), state: reg.active?.state };
  }

  return {
    registerSw, checkPersistence, loginAndSync, lockScreen, unlockOffline,
    recoverWithServerKey, readPartition, queueOutbox, flushOutbox,
    getOutboxSummary, upgradeSchemaToV2, inspectRawIndexedDbText,
    setLastServerContactUtc, checkEvictionStatus, simulateStorageEviction,
    activateSwUpdate,
    getDeviceId: () => deviceId,
    setDeviceId: (id) => { deviceId = id; localStorage.setItem('p00_device_id', id); }
  };
})();
