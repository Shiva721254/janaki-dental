import test from "node:test";
import assert from "node:assert/strict";
import { webcrypto } from "node:crypto";
import {
  MIN_PBKDF2_ITERATIONS,
  SALT_BYTES,
  randomBytes,
  deriveKekFromPassphrase,
  generateDataKey,
  wrapDataKey,
  unwrapDataKey,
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

test("AES-256-GCM wrap/unwrap produces non-extractable DEK and rejects tampered ciphertext or wrong AAD", async () => {
  const salt = randomBytes(webcrypto, SALT_BYTES);
  const kek = await deriveKekFromPassphrase(webcrypto.subtle, "ClinicPin#2026", salt, MIN_PBKDF2_ITERATIONS);
  const rawDek = await generateDataKey(webcrypto.subtle);
  const wrapped = await wrapDataKey(webcrypto, rawDek, kek);
  const unwrappedDek = await unwrapDataKey(webcrypto.subtle, wrapped.wrappedKeyB64, wrapped.ivB64, kek);
  assert.equal(unwrappedDek.extractable, false);

  const synthetic = { patientId: "00000000-0000-0000-0000-000000000010", fullName: "Synthetic Patient A", phone: "+977-9800000001" };
  const enc = await encryptJsonPayload(webcrypto, unwrappedDek, synthetic, "reception_schedule|acc1|entry1");
  assert.equal(enc.ciphertextB64.includes("Synthetic"), false);
  const decrypted = await decryptJsonPayload(webcrypto.subtle, unwrappedDek, enc.ivB64, enc.ciphertextB64, "reception_schedule|acc1|entry1");
  assert.deepEqual(decrypted, synthetic);

  await assert.rejects(() => decryptJsonPayload(webcrypto.subtle, unwrappedDek, enc.ivB64, enc.ciphertextB64, "clinical|acc1|entry1"));
  const tampered = enc.ciphertextB64.slice(0, -2) + (enc.ciphertextB64.endsWith("AA") ? "BB" : "AA");
  await assert.rejects(() => decryptJsonPayload(webcrypto.subtle, unwrappedDek, enc.ivB64, tampered, "reception_schedule|acc1|entry1"));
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
