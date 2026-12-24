// WP06 Isolated client-side ES256 sync receipt verifier per docs/P03-WP05-RECEIPT-WIRE.md (SS-STD-001 v1.0).
// Detached P-256 SHA-256 (RFC 7518 §3.4 64-byte R || S) over exact canonical UTF-8 payload bytes.

const B64URL_PATTERN = /^[A-Za-z0-9_-]+$/;
const UUID_PATTERN = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/;
const KEY_ID_PATTERN = /^[A-Za-z0-9._-]{1,64}$/;
const UTC_MICROS_PATTERN = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2}):(\d{2})\.(\d{6})Z$/;
const ISO_OFFSET_PATTERN = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2}):(\d{2})(?:\.(\d{1,7}))?(Z|([+-])(\d{2}):(\d{2}))$/;
const POS_DECIMAL_PATTERN = /^[1-9]\d*$/;
const MAX_PG_BIGINT = 9223372036854775807n;
const MAX_FUTURE_SKEW_MS = 5 * 60 * 1000;

const CANONICAL_KEYS = [
  "actor_account_id", "device_id", "key_id", "occurred_utc",
  "operation_id", "outcome", "server_row_version", "sync_receipt_id"
];

const decoder = new TextDecoder("utf-8", { fatal: true });

function encodeBase64Url(bytes) {
  let bin = "";
  for (let i = 0; i < bytes.length; i += 1) {
    bin += String.fromCharCode(bytes[i]);
  }
  return btoa(bin).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/g, "");
}

function decodePaddedBytes(padded) {
  const bin = atob(padded);
  const out = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i += 1) {
    out[i] = bin.charCodeAt(i);
  }
  return out;
}

export function decodeBase64UrlStrict(value) {
  if (typeof value !== "string" || value.length === 0 || value.length % 4 === 1 || !B64URL_PATTERN.test(value)) {
    return null;
  }
  const padded = value.replace(/-/g, "+").replace(/_/g, "/") + "=".repeat((4 - (value.length % 4)) % 4);
  try {
    const out = decodePaddedBytes(padded);
    return encodeBase64Url(out) === value ? out : null;
  } catch {
    return null;
  }
}

export async function verifySyncReceipt(subtle, envelope, keyset, expectedBinding, nowUtcMs) {
  if (!Number.isSafeInteger(nowUtcMs) || nowUtcMs <= 0) return fail("invalid_now_timestamp");
  const decoded = decodeEnvelope(envelope);
  if (!decoded.ok) return decoded;
  const parsed = parsePayloadJson(decoded.payloadBytes);
  if (!parsed.ok) return parsed;
  const keyResult = selectVerificationKey(keyset, parsed.data.key_id);
  if (!keyResult.ok) return keyResult;
  const sigValid = await verifyEs256Signature(subtle, keyResult.keyEntry.public_jwk, decoded.payloadBytes, decoded.signatureBytes);
  return sigValid.ok ? validateVerifiedPayload(parsed.data, parsed.rawText, keyResult.keyEntry, expectedBinding, nowUtcMs) : sigValid;
}

function decodeEnvelope(envelope) {
  if (!envelope || typeof envelope !== "object") return fail("invalid_envelope");
  const payloadBytes = decodeBase64UrlStrict(envelope.payload);
  const signatureBytes = decodeBase64UrlStrict(envelope.signature);
  if (!payloadBytes || payloadBytes.byteLength === 0) return fail("invalid_payload_encoding");
  if (!signatureBytes || signatureBytes.byteLength !== 64) return fail("invalid_signature_encoding");
  return { ok: true, payloadBytes, signatureBytes };
}

function parsePayloadJson(payloadBytes) {
  try {
    const rawText = decoder.decode(payloadBytes);
    const data = JSON.parse(rawText);
    if (!data || typeof data !== "object" || Array.isArray(data)) return fail("invalid_receipt_schema");
    return { ok: true, data, rawText };
  } catch {
    return fail("invalid_receipt_json");
  }
}

function selectVerificationKey(keyset, keyId) {
  if (typeof keyId !== "string" || !KEY_ID_PATTERN.test(keyId)) return fail("invalid_key_id");
  if (!Array.isArray(keyset)) return fail("invalid_keyset");
  const matches = keyset.filter((k) => k && k.key_id === keyId);
  if (matches.length !== 1) return fail(matches.length === 0 ? "unknown_key_id" : "ambiguous_key_id");
  const jwkErr = validatePublicJwk(matches[0].public_jwk);
  return jwkErr ? fail(jwkErr) : { ok: true, keyEntry: matches[0] };
}

function validatePublicJwk(jwk) {
  if (!jwk || typeof jwk !== "object" || jwk.kty !== "EC" || jwk.crv !== "P-256") return "malformed_public_key";
  if ("d" in jwk) return "private_key_not_allowed";
  const x = decodeBase64UrlStrict(jwk.x);
  const y = decodeBase64UrlStrict(jwk.y);
  return (!x || x.byteLength !== 32 || !y || y.byteLength !== 32) ? "malformed_public_key" : null;
}

async function verifyEs256Signature(subtle, jwk, payloadBytes, signatureBytes) {
  try {
    const keySpec = { kty: "EC", crv: "P-256", x: jwk.x, y: jwk.y };
    const publicKey = await subtle.importKey("jwk", keySpec, { name: "ECDSA", namedCurve: "P-256" }, false, ["verify"]);
    const verified = await subtle.verify({ name: "ECDSA", hash: "SHA-256" }, publicKey, signatureBytes, payloadBytes);
    return verified ? { ok: true } : fail("invalid_signature");
  } catch {
    return fail("invalid_signature");
  }
}

function validateVerifiedPayload(data, rawText, keyEntry, binding, nowUtcMs) {
  const err = validateCanonicalSchema(data, rawText)
    ?? validateRowVersion(data.outcome, data.server_row_version)
    ?? validateTimestamps(data.occurred_utc, keyEntry, nowUtcMs)
    ?? validateIdentityBinding(data, binding);
  return err ? fail(err) : { ok: true, receipt: data };
}

function validateCanonicalSchema(data, rawText) {
  const keys = Object.keys(data);
  if (keys.length !== CANONICAL_KEYS.length || keys.some((k, i) => k !== CANONICAL_KEYS[i])) return "invalid_receipt_schema";
  if (countTopLevelColons(rawText) !== CANONICAL_KEYS.length) return "non_canonical_receipt_json";
  if (!UUID_PATTERN.test(data.actor_account_id) || !UUID_PATTERN.test(data.operation_id) || !UUID_PATTERN.test(data.sync_receipt_id)) {
    return "invalid_receipt_uuid";
  }
  if (typeof data.device_id !== "string" || data.device_id.length === 0) return "invalid_device_id";
  return (data.outcome === "accepted" || data.outcome === "conflict") ? null : "invalid_receipt_outcome";
}

function stepColonScan(state, ch) {
  if (state.inStr) {
    state.esc = !state.esc && ch === "\\";
    if (!state.esc && ch === "\"") state.inStr = false;
    return;
  }
  if (ch === "\"") state.inStr = true;
  else if (ch === "{" || ch === "[") state.depth += 1;
  else if (ch === "}" || ch === "]") state.depth -= 1;
  else if (ch === ":" && state.depth === 1) state.count += 1;
}

function countTopLevelColons(raw) {
  const state = { depth: 0, inStr: false, esc: false, count: 0 };
  for (let i = 0; i < raw.length; i += 1) {
    stepColonScan(state, raw[i]);
  }
  return state.count;
}

function validateRowVersion(outcome, rawVersion) {
  if (outcome === "conflict" && rawVersion === null) return null;
  if (typeof rawVersion !== "string" || !POS_DECIMAL_PATTERN.test(rawVersion)) return "invalid_row_version";
  return BigInt(rawVersion) <= MAX_PG_BIGINT ? null : "invalid_row_version";
}

function isExactCalendarDate(y, mo, d, h, mi, s) {
  const dt = new Date(Date.UTC(y, mo - 1, d, h, mi, s));
  return dt.getUTCFullYear() === y && dt.getUTCMonth() === mo - 1 && dt.getUTCDate() === d
    && dt.getUTCHours() === h && dt.getUTCMinutes() === mi && dt.getUTCSeconds() === s;
}

function parseStrictUtcMicros(iso) {
  const m = typeof iso === "string" ? UTC_MICROS_PATTERN.exec(iso) : null;
  if (!m) return null;
  const [y, mo, d, h, mi, s] = m.slice(1, 7).map((n) => Number.parseInt(n, 10));
  if (!isExactCalendarDate(y, mo, d, h, mi, s)) return null;
  return Date.UTC(y, mo - 1, d, h, mi, s, Number.parseInt(m[7].slice(0, 3), 10));
}

function parseIsoDateWithOffset(iso) {
  const m = typeof iso === "string" ? ISO_OFFSET_PATTERN.exec(iso) : null;
  if (!m) return null;
  const [y, mo, d, h, mi, s] = m.slice(1, 7).map((n) => Number.parseInt(n, 10));
  if (!isExactCalendarDate(y, mo, d, h, mi, s)) return null;
  const ms = m[7] ? Number.parseInt(m[7].padEnd(3, "0").slice(0, 3), 10) : 0;
  const offsetMin = m[8] === "Z" ? 0 : (m[9] === "+" ? 1 : -1) * (Number.parseInt(m[10], 10) * 60 + Number.parseInt(m[11], 10));
  return Date.UTC(y, mo - 1, d, h, mi, s, ms) - offsetMin * 60000;
}

function validateTimestamps(occurredUtc, keyEntry, nowUtcMs) {
  const occMs = parseStrictUtcMicros(occurredUtc);
  const nbfMs = parseIsoDateWithOffset(keyEntry.not_before_utc);
  const expMs = parseIsoDateWithOffset(keyEntry.expires_utc);
  if (occMs === null) return "invalid_occurred_utc";
  if (nbfMs === null || expMs === null || expMs <= nbfMs) return "invalid_key_window";
  if (occMs > nowUtcMs + MAX_FUTURE_SKEW_MS) return "future_receipt_timestamp";
  if (occMs < nbfMs || nowUtcMs < nbfMs) return "key_not_yet_valid";
  return (occMs >= expMs || nowUtcMs >= expMs) ? "key_expired" : null;
}

function validateIdentityBinding(data, binding) {
  if (!binding || typeof binding !== "object") return "missing_expected_binding";
  if (data.operation_id !== binding.operationId) return "operation_id_mismatch";
  if (data.actor_account_id !== binding.actorAccountId) return "actor_account_id_mismatch";
  return data.device_id === binding.deviceId ? null : "device_id_mismatch";
}

function validateOutboxBinding(outboxEntry, binding) {
  if (!binding || typeof binding !== "object") return "missing_expected_binding";
  if (!outboxEntry || typeof outboxEntry !== "object" || outboxEntry.status !== "pending") return "outbox_not_pending";
  if (outboxEntry.operationId !== binding.operationId) return "outbox_operation_id_mismatch";
  if (outboxEntry.authorAccountId !== binding.actorAccountId) return "outbox_actor_mismatch";
  return (typeof outboxEntry.deviceId === "string" && outboxEntry.deviceId === binding.deviceId) ? null : "outbox_device_mismatch";
}

export async function applyReceiptToOutboxEntry(subtle, outboxEntry, envelope, keyset, expectedBinding, nowUtcMs) {
  const outboxErr = validateOutboxBinding(outboxEntry, expectedBinding);
  if (outboxErr) return { ok: false, reason: outboxErr, outboxEntry };
  const result = await verifySyncReceipt(subtle, envelope, keyset, expectedBinding, nowUtcMs);
  if (!result.ok) return { ok: false, reason: result.reason, outboxEntry };
  const updated = {
    ...outboxEntry, status: result.receipt.outcome,
    syncReceiptId: result.receipt.sync_receipt_id, serverRowVersion: result.receipt.server_row_version
  };
  return { ok: true, receipt: result.receipt, outboxEntry: updated };
}

function fail(reason) {
  return { ok: false, reason };
}

export async function verifyBrowserReceipt(envelope, keyset, binding, nowUtcMs) {
  const subtle = globalThis.crypto?.subtle;
  if (!subtle) return { isValid: false, failureReason: "browser_crypto_unavailable" };
  const result = await verifySyncReceipt(subtle, envelope, keyset, binding, nowUtcMs);
  if (!result.ok) return { isValid: false, failureReason: result.reason };
  const receipt = result.receipt;
  return { isValid: true, outcome: receipt.outcome, serverRowVersion: receipt.server_row_version, syncReceiptId: receipt.sync_receipt_id, failureReason: null };
}
