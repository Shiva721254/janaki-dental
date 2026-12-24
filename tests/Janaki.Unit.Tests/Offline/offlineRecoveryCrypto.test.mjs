// Development-only cryptographic feasibility proof; never a server authorization or KMS proof.
import test from "node:test";
import assert from "node:assert/strict";
import { webcrypto } from "node:crypto";
import { deriveKekFromPassphrase, encryptJsonPayload, decryptJsonPayload, randomBytes } from "../../../src/Janaki.Clinic.Client/wwwroot/js/offlineCrypto.js";

const subtle = webcrypto.subtle;
const encoder = new TextEncoder();
const AES = { name: "AES-GCM", length: 256 };
const RSA = { name: "RSA-OAEP", modulusLength: 3072, publicExponent: new Uint8Array([1, 0, 1]), hash: "SHA-256" };
const BINDING = ["synthetic-account", "synthetic-device", "reception_schedule", "synthetic-recovery-record"];

function envelopeAlgorithm(binding, purpose, challenge = null) {
  return { name: "RSA-OAEP", label: encoder.encode(JSON.stringify([purpose, ...binding, challenge])) };
}

function generateWrappingPair() {
  return subtle.generateKey(RSA, false, ["wrapKey", "unwrapKey"]);
}

async function enrollFixture(recoveryPublicKey, binding) {
  const temporary = await subtle.generateKey(AES, true, ["encrypt", "decrypt"]);
  const escrow = await subtle.wrapKey("raw", temporary, recoveryPublicKey, envelopeAlgorithm(binding, "enrollment"));
  const originalCiphertext = await encryptJsonPayload(webcrypto, temporary, { description: "Synthetic pending appointment" }, "synthetic-operation");
  return { escrow, originalCiphertext };
}

async function rewrapForRecovery(escrow, recoveryPrivateKey, recipientPublicKey, binding, challenge) {
  const temporary = await subtle.unwrapKey("raw", escrow, recoveryPrivateKey, envelopeAlgorithm(binding, "enrollment"), AES, true, ["encrypt", "decrypt"]);
  return subtle.wrapKey("raw", temporary, recipientPublicKey, envelopeAlgorithm(binding, "release", challenge));
}

function recoverInBrowser(wrapped, recipientPrivateKey, binding, challenge) {
  return subtle.unwrapKey("raw", wrapped, recipientPrivateKey, envelopeAlgorithm(binding, "release", challenge), AES, true, ["encrypt", "decrypt"]);
}

async function rewrapWithNewLocalCredential(temporary) {
  const salt = randomBytes(webcrypto, 16);
  const iv = randomBytes(webcrypto, 12);
  const kek = await deriveKekFromPassphrase(subtle, "SyntheticNewPin", salt);
  const wrapped = await subtle.wrapKey("raw", temporary, kek, { name: "AES-GCM", iv });
  return subtle.unwrapKey("raw", wrapped, kek, { name: "AES-GCM", iv }, AES, false, ["encrypt", "decrypt"]);
}

async function assertRecoveryBinding(escrow, server, recipient, challenge, release) {
  const wrongAccount = ["another-account", ...BINDING.slice(1)];
  const wrongDevice = [BINDING[0], "another-device", ...BINDING.slice(2)];
  await assert.rejects(() => rewrapForRecovery(escrow, server.privateKey, recipient.publicKey, wrongAccount, challenge));
  await assert.rejects(() => rewrapForRecovery(escrow, server.privateKey, recipient.publicKey, wrongDevice, challenge));
  await assert.rejects(() => recoverInBrowser(release, recipient.privateKey, BINDING, "wrong-challenge"));
}

async function assertOriginalCiphertextRecovered(recipient, release, challenge, originalCiphertext) {
  const temporary = await recoverInBrowser(release, recipient.privateKey, BINDING, challenge);
  const recovered = await rewrapWithNewLocalCredential(temporary);
  assert.equal(recovered.extractable, false);
  const payload = await decryptJsonPayload(subtle, recovered, originalCiphertext.ivB64, originalCiphertext.ciphertextB64, "synthetic-operation");
  assert.deepEqual(payload, { description: "Synthetic pending appointment" });
}

test("Synthetic recovery cryptographic feasibility: bound enrollment and release rewrap the same DEK into a new local credential", async () => {
  const server = await generateWrappingPair();
  const recipient = await generateWrappingPair();
  const challenge = webcrypto.randomUUID();
  const { escrow, originalCiphertext } = await enrollFixture(server.publicKey, BINDING);
  const release = await rewrapForRecovery(escrow, server.privateKey, recipient.publicKey, BINDING, challenge);
  await assertRecoveryBinding(escrow, server, recipient, challenge, release);
  await assertOriginalCiphertextRecovered(recipient, release, challenge, originalCiphertext);
});
