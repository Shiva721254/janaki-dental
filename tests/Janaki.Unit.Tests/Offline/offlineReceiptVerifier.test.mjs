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
  for (let i = 0; i < bytes.length; i += 1) bin += String.fromCharCode(bytes[i]);
  return btoa(bin).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/g, "");
}

async function generateSyntheticSigningKey(keyId = "wp05-test-key-1", nbf = "2027-03-01T00:00:00.000000Z", exp = "2027-04-01T00:00:00.000000Z") {
  const pair = await webcrypto.subtle.generateKey({ name: "ECDSA", namedCurve: "P-256" }, true, ["sign", "verify"]);
  const jwk = await webcrypto.subtle.exportKey("jwk", pair.publicKey);
  return {
    privateKey: pair.privateKey,
    keyEntry: { key_id: keyId, public_jwk: { kty: jwk.kty, crv: jwk.crv, x: jwk.x, y: jwk.y }, not_before_utc: nbf, expires_utc: exp }
  };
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

test("Valid ES256 accepted (max PG BIGINT decimal string) and conflict (null version) receipts verify and update outbox", async () => {
  const { privateKey, keyEntry } = await generateSyntheticSigningKey();
  const outbox = { operationId: BASE_PAYLOAD.operation_id, authorAccountId: BASE_PAYLOAD.actor_account_id, deviceId: BASE_PAYLOAD.device_id, status: "pending" };
  const acceptedEnv = await signReceiptPayload(privateKey, BASE_PAYLOAD);
  const accRes = await applyReceiptToOutboxEntry(webcrypto.subtle, outbox, acceptedEnv, [keyEntry], BASE_BINDING, NOW_MS);
  assert.equal(accRes.ok, true);
  assert.equal(accRes.outboxEntry.status, "accepted");
  assert.equal(accRes.outboxEntry.serverRowVersion, "9223372036854775807");

  const conflictPayload = { ...BASE_PAYLOAD, outcome: "conflict", server_row_version: null };
  const conflictEnv = await signReceiptPayload(privateKey, conflictPayload);
  const confRes = await applyReceiptToOutboxEntry(webcrypto.subtle, outbox, conflictEnv, [keyEntry], BASE_BINDING, NOW_MS);
  assert.equal(confRes.ok, true);
  assert.equal(confRes.outboxEntry.status, "conflict");
  assert.equal(confRes.outboxEntry.serverRowVersion, null);
});

test("Tampered payload, tampered signature, DER/non-64-byte signature, and padded base64url fail closed without changing outbox", async () => {
  const { privateKey, keyEntry } = await generateSyntheticSigningKey();
  const outbox = { operationId: BASE_PAYLOAD.operation_id, authorAccountId: BASE_PAYLOAD.actor_account_id, deviceId: BASE_PAYLOAD.device_id, status: "pending" };
  const env = await signReceiptPayload(privateKey, BASE_PAYLOAD);

  const tamperedSig = { ...env, signature: env.signature.slice(0, -1) + (env.signature.endsWith("A") ? "B" : "A") };
  const r1 = await applyReceiptToOutboxEntry(webcrypto.subtle, outbox, tamperedSig, [keyEntry], BASE_BINDING, NOW_MS);
  assert.equal(r1.ok, false);
  assert.equal(r1.reason, "invalid_signature");
  assert.equal(r1.outboxEntry.status, "pending");

  const tamperedPayload = { ...env, payload: toBase64Url(encoder.encode(JSON.stringify({ ...BASE_PAYLOAD, server_row_version: "1" }))) };
  const r2 = await verifySyncReceipt(webcrypto.subtle, tamperedPayload, [keyEntry], BASE_BINDING, NOW_MS);
  assert.equal(r2.reason, "invalid_signature");

  const derSized = { ...env, signature: toBase64Url(new Uint8Array(70)) };
  assert.equal((await verifySyncReceipt(webcrypto.subtle, derSized, [keyEntry], BASE_BINDING, NOW_MS)).reason, "invalid_signature_encoding");
  assert.equal((await verifySyncReceipt(webcrypto.subtle, { ...env, payload: env.payload + "=" }, [keyEntry], BASE_BINDING, NOW_MS)).reason, "invalid_payload_encoding");
});

test("Unknown, ambiguous, private-bearing, not-yet-valid, and expired verification keys fail closed", async () => {
  const { privateKey, keyEntry } = await generateSyntheticSigningKey();
  const env = await signReceiptPayload(privateKey, BASE_PAYLOAD);

  assert.equal((await verifySyncReceipt(webcrypto.subtle, env, [], BASE_BINDING, NOW_MS)).reason, "unknown_key_id");
  assert.equal((await verifySyncReceipt(webcrypto.subtle, env, [keyEntry, keyEntry], BASE_BINDING, NOW_MS)).reason, "ambiguous_key_id");

  const leakedPriv = { ...keyEntry, public_jwk: { ...keyEntry.public_jwk, d: "AAAA" } };
  assert.equal((await verifySyncReceipt(webcrypto.subtle, env, [leakedPriv], BASE_BINDING, NOW_MS)).reason, "private_key_not_allowed");

  const futureKey = { ...keyEntry, not_before_utc: "2027-03-11T00:00:00.000000Z" };
  assert.equal((await verifySyncReceipt(webcrypto.subtle, env, [futureKey], BASE_BINDING, NOW_MS)).reason, "key_not_yet_valid");

  const expiredKey = { ...keyEntry, expires_utc: "2027-03-09T00:00:00.000000Z" };
  assert.equal((await verifySyncReceipt(webcrypto.subtle, env, [expiredKey], BASE_BINDING, NOW_MS)).reason, "key_expired");
});

test("Identity binding mismatches, non-string/overflow row versions, bad timestamps, and extra keys fail closed", async () => {
  const { privateKey, keyEntry } = await generateSyntheticSigningKey();
  const validEnv = await signReceiptPayload(privateKey, BASE_PAYLOAD);

  assert.equal((await verifySyncReceipt(webcrypto.subtle, validEnv, [keyEntry], { ...BASE_BINDING, operationId: "99999999-9999-9999-9999-999999999999" }, NOW_MS)).reason, "operation_id_mismatch");
  assert.equal((await verifySyncReceipt(webcrypto.subtle, validEnv, [keyEntry], { ...BASE_BINDING, actorAccountId: "99999999-9999-9999-9999-999999999999" }, NOW_MS)).reason, "actor_account_id_mismatch");
  assert.equal((await verifySyncReceipt(webcrypto.subtle, validEnv, [keyEntry], { ...BASE_BINDING, deviceId: "desk-pc-01" }, NOW_MS)).reason, "device_id_mismatch");

  const numVerEnv = await signReceiptPayload(privateKey, { ...BASE_PAYLOAD, server_row_version: 5 });
  assert.equal((await verifySyncReceipt(webcrypto.subtle, numVerEnv, [keyEntry], BASE_BINDING, NOW_MS)).reason, "invalid_row_version");

  const overflowVerEnv = await signReceiptPayload(privateKey, { ...BASE_PAYLOAD, server_row_version: "9223372036854775808" });
  assert.equal((await verifySyncReceipt(webcrypto.subtle, overflowVerEnv, [keyEntry], BASE_BINDING, NOW_MS)).reason, "invalid_row_version");

  const badUtcEnv = await signReceiptPayload(privateKey, { ...BASE_PAYLOAD, occurred_utc: "2027-03-10T08:15:30Z" });
  assert.equal((await verifySyncReceipt(webcrypto.subtle, badUtcEnv, [keyEntry], BASE_BINDING, NOW_MS)).reason, "invalid_occurred_utc");

  const extraKeyEnv = await signReceiptPayload(privateKey, { ...BASE_PAYLOAD, patient_name: "forbidden" });
  assert.equal((await verifySyncReceipt(webcrypto.subtle, extraKeyEnv, [keyEntry], BASE_BINDING, NOW_MS)).reason, "invalid_receipt_schema");
});

test("Outbox binding mismatch, future receipt timestamps, impossible calendar dates and missing nowUtcMs fail closed", async () => {
  const { privateKey, keyEntry } = await generateSyntheticSigningKey();
  const validEnv = await signReceiptPayload(privateKey, BASE_PAYLOAD);
  const wrongActorOutbox = { operationId: BASE_PAYLOAD.operation_id, authorAccountId: "99999999-9999-9999-9999-999999999999", deviceId: BASE_PAYLOAD.device_id, status: "pending" };
  const rActor = await applyReceiptToOutboxEntry(webcrypto.subtle, wrongActorOutbox, validEnv, [keyEntry], BASE_BINDING, NOW_MS);
  assert.equal(rActor.ok, false);
  assert.equal(rActor.reason, "outbox_actor_mismatch");
  assert.equal(rActor.outboxEntry.status, "pending");

  const alreadyAccepted = { operationId: BASE_PAYLOAD.operation_id, authorAccountId: BASE_PAYLOAD.actor_account_id, deviceId: BASE_PAYLOAD.device_id, status: "accepted" };
  assert.equal((await applyReceiptToOutboxEntry(webcrypto.subtle, alreadyAccepted, validEnv, [keyEntry], BASE_BINDING, NOW_MS)).reason, "outbox_not_pending");

  const futureEnv = await signReceiptPayload(privateKey, { ...BASE_PAYLOAD, occurred_utc: "2027-03-10T08:25:00.000000Z" });
  assert.equal((await verifySyncReceipt(webcrypto.subtle, futureEnv, [keyEntry], BASE_BINDING, NOW_MS)).reason, "future_receipt_timestamp");

  const impossibleCalEnv = await signReceiptPayload(privateKey, { ...BASE_PAYLOAD, occurred_utc: "2027-02-30T08:15:30.000000Z" });
  assert.equal((await verifySyncReceipt(webcrypto.subtle, impossibleCalEnv, [keyEntry], BASE_BINDING, NOW_MS)).reason, "invalid_occurred_utc");

  assert.equal((await verifySyncReceipt(webcrypto.subtle, validEnv, [keyEntry], BASE_BINDING, Number.NaN)).reason, "invalid_now_timestamp");
});
