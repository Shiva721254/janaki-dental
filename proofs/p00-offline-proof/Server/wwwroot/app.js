// NON-PRODUCTION PROTOTYPE ONLY (P00-R01).
// Prototype authentication and recovery key handling are non-production;
// lockScreen() clears JS key references only (not guaranteed physical memory zeroization).

function loadOrCreateDeviceId() {
  let id = localStorage.getItem('p00_device_id');
  if (!id) {
    id = 'dev-' + crypto.randomUUID().slice(0, 8);
    localStorage.setItem('p00_device_id', id);
  }
  return id;
}

const p00State = { dbVersion: 1, activeUser: null, unlockedDeks: {}, deviceId: loadOrCreateDeviceId() };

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

async function postLoginRequest(username, password) {
  return fetch('/api/v1/auth/login', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ username, password })
  });
}

async function syncAllowedPartitions(copy, username, password) {
  for (const part of copy.allowedParts) {
    if (!copy[part]) continue;
    const dek = await tryUnwrapOrCreateDek(part, username, password);
    p00State.unlockedDeks[part] = dek;
    const enc = await CryptoStore.encryptJson(dek, copy[part]);
    await CryptoStore.idbPut('partitions', { part, updatedUtc: copy.generatedUtc, ...enc }, p00State.dbVersion);
  }
}

async function loginAndSync(username, password) {
  const t0 = performance.now();
  lockScreen();
  const res = await postLoginRequest(username, password);
  if (!res.ok) return { ok: false, status: res.status };
  p00State.activeUser = await res.json();
  const copyRes = await fetch('/api/v1/offline-copy', { headers: { 'X-Device-Id': p00State.deviceId } });
  if (!copyRes.ok) return { ok: false, status: copyRes.status };
  const copy = await copyRes.json();
  await finalizeSync(copy, username, password);
  return { ok: true, deviceId: p00State.deviceId, role: p00State.activeUser.role, allowedParts: copy.allowedParts, syncMs: Math.round(performance.now() - t0) };
}

async function finalizeSync(copy, username, password) {
  await syncAllowedPartitions(copy, username, password);
  await CryptoStore.idbPut('meta', { key: 'lastServerContactUtc', value: new Date().toISOString() }, p00State.dbVersion);
  localStorage.setItem('p00_expected_synced', 'true');
}

async function tryUnwrapExistingDek(part, username, password) {
  try {
    return await CryptoStore.unwrapDekForUser(part, username, password, p00State.dbVersion);
  } catch {
    return null;
  }
}

async function createAndUploadRecoveryDek(part) {
  const dek = await CryptoStore.generatePartDek();
  const rawB64 = await CryptoStore.exportDekBase64(dek);
  await fetch('/api/v1/recovery-key', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ deviceId: p00State.deviceId, part, wrappedKeyBase64: rawB64 })
  });
  return dek;
}

async function fetchOrCreateRecoveryDek(part) {
  const recRes = await fetch(`/api/v1/recovery-key/${p00State.deviceId}/${part}`);
  if (!recRes.ok) return createAndUploadRecoveryDek(part);
  const { wrappedKeyBase64 } = await recRes.json();
  return CryptoStore.importDekBase64(wrappedKeyBase64);
}

async function tryUnwrapOrCreateDek(part, username, password) {
  const existing = await tryUnwrapExistingDek(part, username, password);
  if (existing) return existing;
  const dek = await fetchOrCreateRecoveryDek(part);
  await CryptoStore.wrapDekForUser(dek, part, username, password, p00State.dbVersion);
  return dek;
}

function lockScreen() {
  p00State.unlockedDeks = {};
  p00State.activeUser = null;
  document.getElementById('view').textContent = 'LOCKED';
  return { locked: true, unlockedParts: Object.keys(p00State.unlockedDeks) };
}

async function isOfflineCopyExpired(simulatedNowIso) {
  const meta = await CryptoStore.idbGet('meta', 'lastServerContactUtc', p00State.dbVersion);
  if (!meta) return false;
  const nowMs = simulatedNowIso ? Date.parse(simulatedNowIso) : Date.now();
  return (nowMs - Date.parse(meta.value)) / (1000 * 60 * 60 * 24) > 7;
}

async function unlockPartsForUser(username, password) {
  const opened = [];
  for (const part of ['reception', 'clinical']) {
    const dek = await tryUnwrapExistingDek(part, username, password);
    if (dek) {
      p00State.unlockedDeks[part] = dek;
      opened.push(part);
    }
  }
  return opened;
}

async function unlockOffline(username, password, simulatedNowIso = null) {
  lockScreen();
  if (await isOfflineCopyExpired(simulatedNowIso)) return { ok: false, reason: 'offline_7_day_lock' };
  const opened = await unlockPartsForUser(username, password);
  if (opened.length === 0) return { ok: false, reason: 'invalid_secret_or_no_lock' };
  p00State.activeUser = { username };
  return { ok: true, openedParts: opened };
}

async function recoverWithServerKey(username, newPassword, part) {
  const res = await fetch(`/api/v1/recovery-key/${p00State.deviceId}/${part}`);
  if (!res.ok) return { ok: false, status: res.status };
  const { wrappedKeyBase64 } = await res.json();
  const dek = await CryptoStore.importDekBase64(wrappedKeyBase64);
  await CryptoStore.wrapDekForUser(dek, part, username, newPassword, p00State.dbVersion);
  p00State.unlockedDeks[part] = dek;
  return { ok: true, recoveredPart: part };
}

async function readPartition(part) {
  const t0 = performance.now();
  const dek = p00State.unlockedDeks[part];
  if (!dek) return { ok: false, reason: 'part_not_unlocked' };
  const rec = await CryptoStore.idbGet('partitions', part, p00State.dbVersion);
  if (!rec) return { ok: false, reason: 'part_missing' };
  const data = await CryptoStore.decryptJson(dek, rec);
  return { ok: true, readMs: Math.round(performance.now() - t0), data };
}

async function queueOutbox(part, endpoint, payload, operationId = crypto.randomUUID()) {
  const dek = p00State.unlockedDeks[part];
  if (!dek) return { ok: false, reason: 'part_not_unlocked' };
  const enc = await CryptoStore.encryptJson(dek, { endpoint, payload });
  const rec = { operationId, part, state: 'pending', createdUtc: new Date().toISOString(), ...enc };
  await CryptoStore.idbPut('outbox', rec, p00State.dbVersion);
  return { ok: true, operationId, state: 'pending' };
}

function buildOutboxHeaders(opts) {
  const headers = { 'Content-Type': 'application/json', 'X-Client-Version': opts.clientVersion ?? '1.0' };
  if (opts.faultDropResponse) headers['X-Fault-Drop-Response'] = 'true';
  return headers;
}

async function persistOutboxResponse(entry, dek, res) {
  const body = await res.json();
  const newState = res.status === 409 ? (body.state ?? 'conflict') : (res.ok ? 'accepted' : 'error');
  const encReceipt = await CryptoStore.encryptJson(dek, body);
  const updated = { ...entry, state: newState, sentUtc: newState === 'accepted' ? new Date().toISOString() : entry.sentUtc, encryptedReceipt: encReceipt };
  await CryptoStore.idbPut('outbox', updated, p00State.dbVersion);
  return { operationId: entry.operationId, status: res.status, state: newState, receipt: body };
}

async function sendSingleOutboxEntry(entry, dek, opts) {
  const { endpoint, payload } = await CryptoStore.decryptJson(dek, entry);
  try {
    const res = await fetch(endpoint, { method: 'PUT', headers: buildOutboxHeaders(opts), body: JSON.stringify(payload) });
    return await persistOutboxResponse(entry, dek, res);
  } catch (err) {
    return { operationId: entry.operationId, status: 0, state: 'pending_retry', error: String(err) };
  }
}

async function flushOutbox(opts = {}) {
  const entries = await CryptoStore.idbGetAll('outbox', p00State.dbVersion);
  const results = [];
  for (const entry of entries) {
    if (entry.state !== 'pending' && !opts.replaySent) continue;
    const dek = p00State.unlockedDeks[entry.part];
    if (!dek) continue;
    results.push(await sendSingleOutboxEntry(entry, dek, opts));
  }
  return results;
}

async function getOutboxSummary() {
  const entries = await CryptoStore.idbGetAll('outbox', p00State.dbVersion);
  return entries.map(e => ({ operationId: e.operationId, part: e.part, state: e.state }));
}

async function upgradeSchemaToV2() {
  p00State.dbVersion = 2;
  await CryptoStore.idbPut('schema_migrations', { version: 2, migratedUtc: new Date().toISOString() }, 2);
  const entries = await CryptoStore.idbGetAll('outbox', 2);
  return { dbVersion: p00State.dbVersion, preservedOutboxCount: entries.length };
}

async function inspectRawIndexedDbText() {
  const parts = await CryptoStore.idbGetAll('partitions', p00State.dbVersion);
  const outbox = await CryptoStore.idbGetAll('outbox', p00State.dbVersion);
  return JSON.stringify({ parts, outbox });
}

async function setLastServerContactUtc(iso) {
  await CryptoStore.idbPut('meta', { key: 'lastServerContactUtc', value: iso }, p00State.dbVersion);
}

async function checkEvictionStatus() {
  const expected = localStorage.getItem('p00_expected_synced') === 'true';
  const meta = await CryptoStore.idbGet('meta', 'lastServerContactUtc', p00State.dbVersion);
  const parts = await CryptoStore.idbGetAll('partitions', p00State.dbVersion);
  const evicted = expected && (!meta || parts.length === 0);
  return {
    evicted,
    warning: evicted ? 'Offline copy evicted by browser storage; online re-sync required.' : null
  };
}

async function simulateStorageEviction() {
  p00State.unlockedDeks = {};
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

function setDeviceId(id) {
  p00State.deviceId = id;
  localStorage.setItem('p00_device_id', id);
}

window.P00App = {
  registerSw, checkPersistence, loginAndSync, lockScreen, unlockOffline,
  recoverWithServerKey, readPartition, queueOutbox, flushOutbox,
  getOutboxSummary, upgradeSchemaToV2, inspectRawIndexedDbText,
  setLastServerContactUtc, checkEvictionStatus, simulateStorageEviction,
  activateSwUpdate,
  getDeviceId: () => p00State.deviceId,
  setDeviceId
};
