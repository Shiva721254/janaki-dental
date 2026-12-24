import test from "node:test";
import assert from "node:assert/strict";
import { webcrypto } from "node:crypto";
import {
  MIN_PBKDF2_ITERATIONS,
  SALT_BYTES,
  randomBytes,
  deriveKekFromPassphrase,
  generateAndWrapDataKey,
  unwrapDataKey,
  rewrapDataKey,
  encryptJsonPayload,
  decryptJsonPayload
} from "../../../src/Janaki.Clinic.Client/wwwroot/js/offlineCrypto.js";
import {
  PARTITION_RECEPTION,
  PARTITION_CLINICAL,
  assertRoleAllowsPartition,
  validateUnlockWindowMs
} from "../../../src/Janaki.Clinic.Client/wwwroot/js/offlineEncryptedStore.js";

test("PBKDF2-HMAC-SHA256 enforces >= 310,000 iterations and >= 128-bit salt", async () => {
  const shortSalt = new Uint8Array(8);
  const validSalt = randomBytes(webcrypto, SALT_BYTES);
  await assert.rejects(() => deriveKekFromPassphrase(webcrypto.subtle, "Pass#2026", shortSalt), /invalid_salt/);
  await assert.rejects(() => deriveKekFromPassphrase(webcrypto.subtle, "Pass#2026", validSalt, 100000), /insufficient_pbkdf2_iterations/);
  const kek = await deriveKekFromPassphrase(webcrypto.subtle, "Pass#2026", validSalt, MIN_PBKDF2_ITERATIONS);
  assert.equal(kek.extractable, false);
});

async function setupWrappedKeyAndCiphertext() {
  const kek1 = await deriveKekFromPassphrase(webcrypto.subtle, "OldPin#2026", randomBytes(webcrypto, SALT_BYTES), MIN_PBKDF2_ITERATIONS);
  const wrapped = await generateAndWrapDataKey(webcrypto, kek1);
  const synthetic = { patientId: "00000000-0000-0000-0000-000000000010", fullName: "Synthetic Patient A" };
  const aad = "outbox|op-1|acc1|dev-1|reception_schedule|v1|t1000";
  const enc = await encryptJsonPayload(webcrypto, wrapped.dek, synthetic, aad);
  return { kek1, wrapped, synthetic, aad, enc };
}

test("generateAndWrapDataKey never exposes extractable DEK and rewrapDataKey preserves ciphertext", async () => {
  const { kek1, wrapped, synthetic, aad, enc } = await setupWrappedKeyAndCiphertext();
  assert.equal(wrapped.dek.extractable, false);
  assert.equal(enc.ciphertextB64.includes("Synthetic"), false);
  const kek2 = await deriveKekFromPassphrase(webcrypto.subtle, "NewPin#2026", randomBytes(webcrypto, SALT_BYTES), MIN_PBKDF2_ITERATIONS);
  const rotated = await rewrapDataKey(webcrypto, kek1, kek2, wrapped.wrappedKeyB64, wrapped.ivB64);
  assert.equal(rotated.dek.extractable, false);
  assert.deepEqual(await decryptJsonPayload(webcrypto.subtle, rotated.dek, enc.ivB64, enc.ciphertextB64, aad), synthetic);
  await assert.rejects(() => decryptJsonPayload(webcrypto.subtle, rotated.dek, enc.ivB64, enc.ciphertextB64, "outbox|op-1|acc1|dev-1|reception_schedule|v2|t1000"));
  await assert.rejects(() => unwrapDataKey(webcrypto.subtle, rotated.wrappedKeyB64, rotated.ivB64, kek1));
});

test("Role partition guard and offline unlock window bounds fail closed", () => {
  assert.doesNotThrow(() => assertRoleAllowsPartition(["Receptionist"], PARTITION_RECEPTION));
  assert.throws(() => assertRoleAllowsPartition(["Receptionist"], PARTITION_CLINICAL), /role_partition_denied/);
  assert.throws(() => assertRoleAllowsPartition(["Administrator"], PARTITION_CLINICAL), /role_partition_denied/);
  assert.doesNotThrow(() => assertRoleAllowsPartition(["Dentist"], PARTITION_CLINICAL));
  assert.equal(validateUnlockWindowMs(12 * 3600 * 1000), 12 * 3600 * 1000);
  assert.throws(() => validateUnlockWindowMs(11 * 3600 * 1000), /invalid_offline_unlock_window/);
  assert.throws(() => validateUnlockWindowMs(8 * 24 * 3600 * 1000), /invalid_offline_unlock_window/);
});
