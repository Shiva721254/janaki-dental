import test from "node:test";
import assert from "node:assert/strict";
import { webcrypto } from "node:crypto";
import {
  verifySyncReceipt,
  applyReceiptToOutboxEntry
} from "../../../src/Janaki.Clinic.Client/wwwroot/js/offlineReceiptVerifier.js";

const encoder = new TextEncoder();

function toBase64Url(bytes) {
  let bin = "";
  for (let i = 0; i < bytes.length; i += 1) {
    bin += String.fromCharCode(bytes[i]);
  }
  return btoa(bin).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/g, "");
}

async function generateSyntheticSigningKey(keyId = "wp05-test-key-1", nbf = "2027-03-01T00:00:00.000000Z", exp = "2027-04-01T00:00:00.000000Z") {
  const pair = await webcrypto.subtle.generateKey({ name: "ECDSA", namedCurve: "P-256" }, true, ["sign", "verify"]);
  const jwk = await webcrypto.subtle.exportKey("jwk", pair.publicKey);
  const publicJwk = { kty: jwk.kty, crv: jwk.crv, x: jwk.x, y: jwk.y };
  return { privateKey: pair.privateKey, keyEntry: { key_id: keyId, public_jwk: publicJwk, not_before_utc: nbf, expires_utc: exp } };
}

async function signReceiptPayload(privateKey, payloadObj) {
  const payloadBytes = encoder.encode(JSON.stringify(payloadObj));
  const sigBuf = await webcrypto.subtle.sign({ name: "ECDSA", hash: "SHA-256" }, privateKey, payloadBytes);
  return { payload: toBase64Url(payloadBytes), signature: toBase64Url(new Uint8Array(sigBuf)) };
}

const BASE_PAYLOAD = {
  actor_account_id: "11111111-1111-1111-1111-111111111111",
  device_id: "Desk-PC-01",
  key_id: "wp05-test-key-1",
  occurred_utc: "2027-03-10T08:15:30.123456Z",
  operation_id: "22222222-2222-2222-2222-222222222222",
  outcome: "accepted",
  server_row_version: "9223372036854775807",
  sync_receipt_id: "33333333-3333-3333-3333-333333333333"
};

const BASE_BINDING = {
  operationId: BASE_PAYLOAD.operation_id,
  actorAccountId: BASE_PAYLOAD.actor_account_id,
  deviceId: BASE_PAYLOAD.device_id
};

const NOW_MS = Date.parse("2027-03-10T08:16:00.000Z");

function makePendingOutbox(overrides = {}) {
  return {
    operationId: BASE_PAYLOAD.operation_id,
    authorAccountId: BASE_PAYLOAD.actor_account_id,
    deviceId: BASE_PAYLOAD.device_id,
    status: "pending",
    ...overrides
  };
}

async function assertReceiptReason(env, keys, binding, expectedReason, nowMs = NOW_MS) {
  const res = await verifySyncReceipt(webcrypto.subtle, env, keys, binding, nowMs);
  assert.equal(res.reason, expectedReason);
}

test("Valid ES256 accepted (max PG BIGINT decimal string) receipt updates outbox", async () => {
  const { privateKey, keyEntry } = await generateSyntheticSigningKey();
  const acceptedEnv = await signReceiptPayload(privateKey, BASE_PAYLOAD);
  const accRes = await applyReceiptToOutboxEntry(webcrypto.subtle, makePendingOutbox(), acceptedEnv, [keyEntry], BASE_BINDING, NOW_MS);
  assert.equal(accRes.ok, true);
  assert.equal(accRes.outboxEntry.status, "accepted");
  assert.equal(accRes.outboxEntry.serverRowVersion, "9223372036854775807");
});

test("Valid ES256 conflict receipt with null row version updates outbox", async () => {
  const { privateKey, keyEntry } = await generateSyntheticSigningKey();
  const conflictEnv = await signReceiptPayload(privateKey, { ...BASE_PAYLOAD, outcome: "conflict", server_row_version: null });
  const confRes = await applyReceiptToOutboxEntry(webcrypto.subtle, makePendingOutbox(), conflictEnv, [keyEntry], BASE_BINDING, NOW_MS);
  assert.equal(confRes.ok, true);
  assert.equal(confRes.outboxEntry.status, "conflict");
  assert.equal(confRes.outboxEntry.serverRowVersion, null);
});

test("Tampered signature and tampered payload fail closed without changing outbox", async () => {
  const { privateKey, keyEntry } = await generateSyntheticSigningKey();
  const env = await signReceiptPayload(privateKey, BASE_PAYLOAD);
  const flipped = (env.signature[0] === "A" ? "B" : "A") + env.signature.slice(1);
  const r1 = await applyReceiptToOutboxEntry(webcrypto.subtle, makePendingOutbox(), { ...env, signature: flipped }, [keyEntry], BASE_BINDING, NOW_MS);
  assert.equal(r1.ok, false);
  assert.equal(r1.reason, "invalid_signature");
  assert.equal(r1.outboxEntry.status, "pending");
  const tamperedPayload = { ...env, payload: toBase64Url(encoder.encode(JSON.stringify({ ...BASE_PAYLOAD, server_row_version: "1" }))) };
  await assertReceiptReason(tamperedPayload, [keyEntry], BASE_BINDING, "invalid_signature");
});

test("DER/non-64-byte signature and padded base64url fail closed", async () => {
  const { privateKey, keyEntry } = await generateSyntheticSigningKey();
  const env = await signReceiptPayload(privateKey, BASE_PAYLOAD);
  await assertReceiptReason({ ...env, signature: toBase64Url(new Uint8Array(70)) }, [keyEntry], BASE_BINDING, "invalid_signature_encoding");
  await assertReceiptReason({ ...env, payload: env.payload + "=" }, [keyEntry], BASE_BINDING, "invalid_payload_encoding");
});

test("Unknown, ambiguous, private-bearing, not-yet-valid, and expired verification keys fail closed", async () => {
  const { privateKey, keyEntry } = await generateSyntheticSigningKey();
  const env = await signReceiptPayload(privateKey, BASE_PAYLOAD);
  await assertReceiptReason(env, [], BASE_BINDING, "unknown_key_id");
  await assertReceiptReason(env, [keyEntry, keyEntry], BASE_BINDING, "ambiguous_key_id");
  await assertReceiptReason(env, [{ ...keyEntry, public_jwk: { ...keyEntry.public_jwk, d: "AAAA" } }], BASE_BINDING, "private_key_not_allowed");
  await assertReceiptReason(env, [{ ...keyEntry, not_before_utc: "2027-03-11T00:00:00.000000Z" }], BASE_BINDING, "key_not_yet_valid");
  await assertReceiptReason(env, [{ ...keyEntry, expires_utc: "2027-03-09T00:00:00.000000Z" }], BASE_BINDING, "key_expired");
});

test("Identity binding mismatches fail closed", async () => {
  const { privateKey, keyEntry } = await generateSyntheticSigningKey();
  const validEnv = await signReceiptPayload(privateKey, BASE_PAYLOAD);
  await assertReceiptReason(validEnv, [keyEntry], { ...BASE_BINDING, operationId: "99999999-9999-9999-9999-999999999999" }, "operation_id_mismatch");
  await assertReceiptReason(validEnv, [keyEntry], { ...BASE_BINDING, actorAccountId: "99999999-9999-9999-9999-999999999999" }, "actor_account_id_mismatch");
  await assertReceiptReason(validEnv, [keyEntry], { ...BASE_BINDING, deviceId: "desk-pc-01" }, "device_id_mismatch");
});

test("Non-string/overflow row versions, bad timestamps, and extra keys fail closed", async () => {
  const { privateKey, keyEntry } = await generateSyntheticSigningKey();
  await assertReceiptReason(await signReceiptPayload(privateKey, { ...BASE_PAYLOAD, server_row_version: 5 }), [keyEntry], BASE_BINDING, "invalid_row_version");
  await assertReceiptReason(await signReceiptPayload(privateKey, { ...BASE_PAYLOAD, server_row_version: "9223372036854775808" }), [keyEntry], BASE_BINDING, "invalid_row_version");
  await assertReceiptReason(await signReceiptPayload(privateKey, { ...BASE_PAYLOAD, occurred_utc: "2027-03-10T08:15:30Z" }), [keyEntry], BASE_BINDING, "invalid_occurred_utc");
  await assertReceiptReason(await signReceiptPayload(privateKey, { ...BASE_PAYLOAD, patient_name: "forbidden" }), [keyEntry], BASE_BINDING, "invalid_receipt_schema");
});

test("Outbox actor/status mismatch, future timestamps, impossible dates and NaN nowUtcMs fail closed", async () => {
  const { privateKey, keyEntry } = await generateSyntheticSigningKey();
  const validEnv = await signReceiptPayload(privateKey, BASE_PAYLOAD);
  const rActor = await applyReceiptToOutboxEntry(webcrypto.subtle, makePendingOutbox({ authorAccountId: "99999999-9999-9999-9999-999999999999" }), validEnv, [keyEntry], BASE_BINDING, NOW_MS);
  assert.equal(rActor.reason, "outbox_actor_mismatch");
  const rDone = await applyReceiptToOutboxEntry(webcrypto.subtle, makePendingOutbox({ status: "accepted" }), validEnv, [keyEntry], BASE_BINDING, NOW_MS);
  assert.equal(rDone.reason, "outbox_not_pending");
  await assertReceiptReason(await signReceiptPayload(privateKey, { ...BASE_PAYLOAD, occurred_utc: "2027-03-10T08:25:00.000000Z" }), [keyEntry], BASE_BINDING, "future_receipt_timestamp");
  await assertReceiptReason(await signReceiptPayload(privateKey, { ...BASE_PAYLOAD, occurred_utc: "2027-02-30T08:15:30.000000Z" }), [keyEntry], BASE_BINDING, "invalid_occurred_utc");
  await assertReceiptReason(validEnv, [keyEntry], BASE_BINDING, "invalid_now_timestamp", Number.NaN);
});
