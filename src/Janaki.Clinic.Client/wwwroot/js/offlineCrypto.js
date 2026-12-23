// WP06 WebCrypto AES-256-GCM & PBKDF2-HMAC-SHA256 (>= 310,000 iterations) helper (SS-STD-001 v1.0).

export const MIN_PBKDF2_ITERATIONS = 310000;
export const SALT_BYTES = 16;
export const IV_BYTES = 12;
export const DEK_BITS = 256;

const encoder = new TextEncoder();
const decoder = new TextDecoder();

export function toBase64(bytes) {
  let binary = "";
  for (let i = 0; i < bytes.length; i += 1) binary += String.fromCharCode(bytes[i]);
  return btoa(binary);
}

export function fromBase64(b64) {
  const binary = atob(b64);
  const out = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i += 1) out[i] = binary.charCodeAt(i);
  return out;
}

export function randomBytes(cryptoObj, length) {
  const buf = new Uint8Array(length);
  cryptoObj.getRandomValues(buf);
  return buf;
}

export async function deriveKekFromPassphrase(subtle, passphrase, saltBytes, iterations = MIN_PBKDF2_ITERATIONS) {
  if (!passphrase || typeof passphrase !== "string") throw new Error("passphrase_required");
  if (!(saltBytes instanceof Uint8Array) || saltBytes.byteLength < SALT_BYTES) throw new Error("invalid_salt");
  if (!Number.isSafeInteger(iterations) || iterations < MIN_PBKDF2_ITERATIONS) throw new Error("insufficient_pbkdf2_iterations");
  const keyMaterial = await subtle.importKey("raw", encoder.encode(passphrase), "PBKDF2", false, ["deriveKey"]);
  return await subtle.deriveKey(
    { name: "PBKDF2", salt: saltBytes, iterations, hash: "SHA-256" },
    keyMaterial,
    { name: "AES-GCM", length: DEK_BITS },
    false,
    ["wrapKey", "unwrapKey"]
  );
}

export async function generateDataKey(subtle) {
  return await subtle.generateKey({ name: "AES-GCM", length: DEK_BITS }, true, ["encrypt", "decrypt"]);
}

export async function wrapDataKey(cryptoObj, dek, kek) {
  const iv = randomBytes(cryptoObj, IV_BYTES);
  const wrapped = await cryptoObj.subtle.wrapKey("raw", dek, kek, { name: "AES-GCM", iv });
  return { ivB64: toBase64(iv), wrappedKeyB64: toBase64(new Uint8Array(wrapped)) };
}

export async function unwrapDataKey(subtle, wrappedKeyB64, ivB64, kek) {
  const wrapped = fromBase64(wrappedKeyB64);
  const iv = fromBase64(ivB64);
  return await subtle.unwrapKey(
    "raw", wrapped, kek, { name: "AES-GCM", iv },
    { name: "AES-GCM", length: DEK_BITS }, false, ["encrypt", "decrypt"]
  );
}

export async function encryptJsonPayload(cryptoObj, dek, payload, aadText) {
  const iv = randomBytes(cryptoObj, IV_BYTES);
  const plaintext = encoder.encode(JSON.stringify(payload));
  const additionalData = encoder.encode(aadText);
  const cipher = await cryptoObj.subtle.encrypt({ name: "AES-GCM", iv, additionalData }, dek, plaintext);
  return { ivB64: toBase64(iv), ciphertextB64: toBase64(new Uint8Array(cipher)) };
}

export async function decryptJsonPayload(subtle, dek, ivB64, ciphertextB64, aadText) {
  const iv = fromBase64(ivB64);
  const cipher = fromBase64(ciphertextB64);
  const additionalData = encoder.encode(aadText);
  const plain = await subtle.decrypt({ name: "AES-GCM", iv, additionalData }, dek, cipher);
  return JSON.parse(decoder.decode(plain));
}
