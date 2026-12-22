// ADR-09 Encrypted Role-Partitioned IndexedDB Store (P00 Proof Only)
const DB_NAME = 'p00_janaki_offline';
const PBKDF2_ITERATIONS = 100000; // fast enough for automated multi-browser proof, still slow KDF

function toB64(buf) {
  return btoa(String.fromCharCode(...new Uint8Array(buf)));
}

function fromB64(b64) {
  return Uint8Array.from(atob(b64), c => c.charCodeAt(0));
}

function openDb(version = 1) {
  return new Promise((resolve, reject) => {
    const req = indexedDB.open(DB_NAME, version);
    req.onupgradeneeded = (e) => {
      const db = req.result;
      if (!db.objectStoreNames.contains('key_locks')) db.createObjectStore('key_locks', { keyPath: 'id' });
      if (!db.objectStoreNames.contains('partitions')) db.createObjectStore('partitions', { keyPath: 'part' });
      if (!db.objectStoreNames.contains('outbox')) db.createObjectStore('outbox', { keyPath: 'operationId' });
      if (!db.objectStoreNames.contains('meta')) db.createObjectStore('meta', { keyPath: 'key' });
      if (e.oldVersion < 2 && version >= 2) {
        if (!db.objectStoreNames.contains('schema_migrations')) {
          db.createObjectStore('schema_migrations', { keyPath: 'version' });
        }
      }
    };
    req.onsuccess = () => resolve(req.result);
    req.onerror = () => reject(req.error);
  });
}

async function idbPut(storeName, value, version) {
  const db = await openDb(version);
  return new Promise((resolve, reject) => {
    const tx = db.transaction(storeName, 'readwrite');
    tx.objectStore(storeName).put(value);
    tx.oncomplete = () => { db.close(); resolve(); };
    tx.onerror = () => { db.close(); reject(tx.error); };
  });
}

async function idbGet(storeName, key, version) {
  const db = await openDb(version);
  return new Promise((resolve, reject) => {
    const tx = db.transaction(storeName, 'readonly');
    const req = tx.objectStore(storeName).get(key);
    req.onsuccess = () => { db.close(); resolve(req.result ?? null); };
    req.onerror = () => { db.close(); reject(req.error); };
  });
}

async function idbGetAll(storeName, version) {
  const db = await openDb(version);
  return new Promise((resolve, reject) => {
    const tx = db.transaction(storeName, 'readonly');
    const req = tx.objectStore(storeName).getAll();
    req.onsuccess = () => { db.close(); resolve(req.result ?? []); };
    req.onerror = () => { db.close(); reject(req.error); };
  });
}

async function deriveKek(password, salt) {
  const baseKey = await crypto.subtle.importKey(
    'raw', new TextEncoder().encode(password), 'PBKDF2', false, ['deriveKey']
  );
  return crypto.subtle.deriveKey(
    { name: 'PBKDF2', salt, iterations: PBKDF2_ITERATIONS, hash: 'SHA-256' },
    baseKey,
    { name: 'AES-GCM', length: 256 },
    false,
    ['wrapKey', 'unwrapKey']
  );
}

async function generatePartDek() {
  return crypto.subtle.generateKey({ name: 'AES-GCM', length: 256 }, true, ['encrypt', 'decrypt']);
}

async function wrapDekForUser(dek, part, username, password, version) {
  const salt = crypto.getRandomValues(new Uint8Array(16));
  const iv = crypto.getRandomValues(new Uint8Array(12));
  const kek = await deriveKek(password, salt);
  const wrapped = await crypto.subtle.wrapKey('raw', dek, kek, { name: 'AES-GCM', iv });
  await idbPut('key_locks', {
    id: `${part}:${username}`,
    part,
    username,
    salt: toB64(salt),
    iv: toB64(iv),
    wrappedDek: toB64(wrapped)
  }, version);
}

async function unwrapDekForUser(part, username, password, version) {
  const rec = await idbGet('key_locks', `${part}:${username}`, version);
  if (!rec) return null;
  const kek = await deriveKek(password, fromB64(rec.salt));
  return crypto.subtle.unwrapKey(
    'raw', fromB64(rec.wrappedDek), kek,
    { name: 'AES-GCM', iv: fromB64(rec.iv) },
    { name: 'AES-GCM', length: 256 }, true, ['encrypt', 'decrypt']
  );
}

async function exportDekBase64(dek) {
  return toB64(await crypto.subtle.exportKey('raw', dek));
}

async function importDekBase64(b64) {
  return crypto.subtle.importKey('raw', fromB64(b64), { name: 'AES-GCM', length: 256 }, true, ['encrypt', 'decrypt']);
}

async function encryptJson(dek, obj) {
  const iv = crypto.getRandomValues(new Uint8Array(12));
  const data = new TextEncoder().encode(JSON.stringify(obj));
  const ct = await crypto.subtle.encrypt({ name: 'AES-GCM', iv }, dek, data);
  return { iv: toB64(iv), ct: toB64(ct) };
}

async function decryptJson(dek, blob) {
  const pt = await crypto.subtle.decrypt({ name: 'AES-GCM', iv: fromB64(blob.iv) }, dek, fromB64(blob.ct));
  return JSON.parse(new TextDecoder().decode(pt));
}

window.CryptoStore = {
  openDb, idbPut, idbGet, idbGetAll,
  generatePartDek, wrapDekForUser, unwrapDekForUser,
  exportDekBase64, importDekBase64, encryptJson, decryptJson
};
