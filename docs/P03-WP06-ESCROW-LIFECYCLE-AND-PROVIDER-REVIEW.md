# P03 WP06 — escrow lifecycle and provider acceptance review

Date: 25 December 2026  
Status: **proposed design and provider feasibility review; not approved for implementation or production**. Companion to [recovery protocol and evidence](P03-WP06-RECOVERY-PROTOCOL-PROPOSAL.md) and [integrated acceptance](P03-WP08-INTEGRATED-ACCEPTANCE.md). No endpoint, escrow enrollment, provider, key release, or production entitlement is introduced by this document.

## 1. Decision boundary

The synthetic RSA-OAEP/SHA-256 (3072-bit) WebCrypto recovery proof uses distinct nonempty context-bound enrollment and release labels. A provider must match that exact cryptographic profile and trust boundary; its marketing description of RSA-OAEP is insufficient. The existing immutable challenge consumption and candidate reservation ledger is evidence of a candidate authorization flow, not a release grant. The unavailable provider remains the default. Do not configure cloud resources, incur cost, generate operational keys or relax labels to fit a vendor before a reviewed decision.

P03 scope remains the nonclinical `reception_schedule` partition only, original account and registered device, with the current permitted role/permission and security-state checks. A replacement device, clinical partitions, cross-account recovery and administrator override are not authorized. The clinic API must never receive a raw DEK. An isolated trusted service handling transient clear key material would require explicit separate security approval; no assumption that this is permitted.

## 2. Enrollment and lifecycle

Proposed stored identity: recovery record ID and monotonically increasing record version; account, registered device, partition; security-state snapshot (roles, account security stamp and device credential version); provider key identifier and immutable wrapping-key version; algorithm/profile identifier; immutable escrow envelope and its digest; timestamps and status transitions. These are sensitive metadata, accessible only to stated roles. IDs and digests are not credentials. The key envelope is not a log value.

| State | Meaning and permitted transition |
|---|---|
| Not enrolled | No usable escrow. A verified eligible session can start new staged enrollment; existing sealed records cannot be reset because no escrow exists. |
| Staged | Candidate envelope and binding have been recorded. No recovery grant. Duplicate exact enrollment request may return prior status; conflicting envelope/binding must fail. |
| Verified | Required provider and browser confirmation evidence is bound to the exact version and envelope, with authenticated session and device revalidated. Not yet a release grant. |
| Active | Activation has committed with audit and version compare-and-set. Only this state may be considered for future recovery authorization. |
| Suspended | Device/account/role/security change or ambiguous lifecycle event: deny new authorization until reviewed and revalidated. |
| Superseded / retired | Previous wrapping version retained as required; not automatically eligible for new authorization or deletion. |
| Revoked / compromised | Reject release and invalidate outstanding authorizations. Preserve evidence and affected ciphertext; no silent reactivation. |

A staged record or browser-supplied success flag must not activate escrow. Require approved verification of the escrowed DEK relationship to the actual local vault (e.g. authenticated synthetic sentinel under the same DEK, with a round-trip challenge in an approved trusted boundary and confirmation by the eligible device). A browser confirmation alone cannot establish truth against malicious client code; assurance and recipient proof-of-possession require cryptographic review. No home-grown proof protocol is approved here. Neither a public key nor its thumbprint alone proves possession. Activation must commit a verified version and append-only transition audit atomically; acknowledgement lost after commit must be handled by querying the committed status with the original authenticated binding, not replacing the DEK.

Proposed future policy: an escrow-required new offline partition cannot accept durable offline writes until activation acknowledgement. Existing unescrowed partitions require explicit handling without discarding pending records; this is not a retroactive change to current development behavior. Password changes rewrap the same DEK, not pending ciphertext. Provider wrapping-key rotation is separate from DEK rotation and recovery record versioning: create and verify a successor envelope before retiring the prior envelope; no deletion until pending records, backups/restoration, approved retention and destruction rules are reconciled. A compromised old key cannot be made safe retroactively by rewrapping. Freeze affected releases and use a reviewed incident and migration procedure.

## 3. Durable release authorization and failure semantics

1. Verify a live server-derived session, exact registered device and account, permission, security stamps/credential version, role snapshot, approved fresh factor provenance and recipient proof-of-possession. The existing proposed exclusive windows (MFA under five minutes, challenge at most two minutes, step-up evidence under one minute) are candidate policy, not production approval.
2. Within a clinic transaction, lock/revalidate the active escrow record version and challenge, current session/account/device state and expiry; consume challenge and link the existing candidate reservation to a separately designed one-time **release authorization**. Bind exact envelope digest, provider/profile/key version, recipient key digest, session, record binding, expiry and unique authorization ID. Write authorization and audit atomically, then commit. Rollback must prevent any provider effect.
3. Dedicated provider boundary independently authenticates the calling service and validates committed authorization, scope, envelope digest, current revocation/expiry and exact recipient binding. A database candidate ID, arbitrary ciphertext request or application runtime insertion is insufficient authority. No arbitrary decrypt capability for clinic API principals. Separate provider identity, least privilege and independently enforced dispatch state are required.
4. The provider performs the approved unwrap/rewrap operation and returns only the recipient-bound envelope with necessary public metadata. Never expose a raw DEK to the clinic API, telemetry, database, HTTP response or support interface. Revalidate authorization/current account, device, session and escrow state before response; persist outcome and safe audit. Response is no-store; rejection remains locked. A revocation after release cannot retract already delivered material.
5. The client locally rewraps the same DEK under a fresh password-derived KEK, retains a non-extractable working DEK, proves existing ciphertext decrypts, atomically establishes local state and preserves the pending outbox. Missing ciphertext cannot be reconstructed by escrow. Only separately verified synchronization receipts can change pending/conflict status.

Database uniqueness is not exactly-once behavior across an external provider/network. Specify a single authorized dispatch and provider-managed idempotent result for the *same* exact binding if the provider supports it. A timeout after dispatch is ambiguous: remain sealed and record a safe uncertain outcome; do not blindly retry under the same authorization or issue a second release. A separate reviewed reconciliation/new fresh challenge may be required. Do not replay a response after revocation or expiry. Any temporary storage of recipient-wrapped output needs an expressly reviewed TTL, binding, access controls and deletion; never persist raw key material. Audit only safe events/identifiers/outcomes; exclude passwords, MFA codes, tokens, private keys, DEKs and envelopes from logs. Apply rate limits and investigate abuse without leaking other partitions or accounts.

## 4. Provider feasibility and recommendation

| Candidate | Verified evidence and limitations | Disposition |
|---|---|---|
| Standard AWS KMS asymmetric RSA-OAEP-SHA-256 decrypt | AWS specifies an empty OAEP label; asymmetric KMS does not support KMS encryption context. Direct decrypt does not match the nonempty enrollment-label contract. Normal Decrypt returns plaintext; the attested Recipient pathway targets an attestation key, not proof of arbitrary browser-recipient rewrap. | Reject direct use for the current cryptographic profile. |
| Azure Managed HSM RSA-3072/OAEP-256 | Documentation lists RSA key sizes/operations and an unwrap API. Exact nonempty label and provider-contained arbitrary recipient rewrap not established by this review. | Unverified; do not select merely on RSA-OAEP support. |
| Google Cloud KMS asymmetric decrypt | REST response includes plaintext. Exact nonempty label and isolated rewrap boundary not established in this review. | Unverified; direct plaintext output to clinic API prohibited. |
| Dedicated label-capable HSM / isolated recovery boundary | Candidate class of solution, not a confirmed vendor. Must prove exact label bytes, key version, recipient binding and no clinic API plaintext, including malicious caller and failure cases. | Preferred investigation path; cost, operation and security review required. |

Recommendation: preserve current context-bound profile and evaluate a provider that demonstrably meets it and the trust boundary. If a cost/operability analysis instead favors standard KMS, require a versioned ADR with reviewed alternative authenticated context binding, explicit migration and downgrade prevention; never simply omit OAEP labels or silently use an empty-label fallback. Consider recovery availability and blast radius, independent provider authorization, provider lock-in, operational separation, backups/restores, region and legal/clinic requirements before selecting. No selection, subscription, deployment, or real enrollment has been authorized.

Official references checked 25 December 2026 (provider feature evidence, not security certification):
- AWS KMS key specs and RSA encryption algorithms: https://docs.aws.amazon.com/kms/latest/developerguide/symm-asymm-choose-key-spec.html
- AWS KMS encryption context: https://docs.aws.amazon.com/kms/latest/developerguide/encrypt_context.html
- AWS KMS Decrypt API and attested Recipient: https://docs.aws.amazon.com/kms/latest/APIReference/API_Decrypt.html
- Azure Key Vault / Managed HSM key types and algorithms: https://learn.microsoft.com/en-us/azure/key-vault/keys/about-keys
- Azure Managed HSM REST unwrap: https://learn.microsoft.com/en-us/rest/api/keyvault/keys/unwrap-key/unwrap-key
- Google Cloud KMS asymmetricDecrypt API: https://cloud.google.com/kms/docs/reference/rest/v1/projects.locations.keyRings.cryptoKeys.cryptoKeyVersions/asymmetricDecrypt
- NIST SP 800-57 Part 1 Rev. 5: https://csrc.nist.gov/pubs/sp/800/57/pt1/r5/final

## 5. Acceptance checklist (proposed; no new tests claimed)

| Area | Required negative and positive evidence |
|---|---|
| Cryptographic profile | Real provider against exact WebCrypto label bytes; wrong/empty label fails, all account/device/partition/version/recipient/challenge mismatches fail; exact key version verified; no downgrade or ambiguous encoding. |
| Enrollment | Staged, corrupted, conflicting, stale, unauthorized, non-possessing recipient or ambiguous acknowledgement cannot activate; eligible round-trip and exact-idempotent acknowledgement succeed; rollback/audit failure leaves no active enrollment. |
| Authorization | Forged reservation, unauthorized provider principal, expired evidence, account/device/role/stamp change, revoked/suspended/retired record, replay and concurrent callers deny. Test both provider-dispatch and response-time revocation races; document unavoidable post-delivery limit. |
| Boundary | Demonstrate provider key non-exportability, least privilege, raw DEK never visible to clinic API, raw material never persisted or logged, recipient possession and final non-extractable client working key. |
| Failure | Provider outage, misconfiguration, timeouts before/after dispatch, malformed results, audit rollback, duplicate request and competing authorization. No blind retry or loss of sealed data; reconciliation documented. |
| Lifecycle | Versioned rotation with old envelope intact until successor verified; independent restore drill, retention/destruction approval, compromised-key freeze, no escrow and missing-ciphertext states. |
| Staff-facing integration | Live WASM/API/PG18 synthetic tests, actual outage, two tabs, exact inactivity boundary, recovery/reload, real UI pending/conflict preservation and signed receipt verification. |
| Operational protection | Rate limits, access isolation, monitoring/incident response, backup/restore evidence, independent security review and approved provider/staging configuration. |

Existing synthetic crypto, candidate eligibility/evidence/persistence and passive-session tests do not constitute provider acceptance or full recovery. Development proof and real controlled staging validation must remain separate. Do not mark WP06 or WP08 accepted on the strength of this review. Existing V16 role confirmation from two clinic sources, V18 Kathmandu–EU connectivity/outage and shared-device measurements, OFF-02 installed PWA persistence, OFF-05 OS reboot, OP-02 provider written verification (including PostgreSQL guarantees and second immutable EU backup provider) and other retained obligations remain open as applicable. No patient data, release/deployment or production cost in P03.

## Synthetic profile regression evidence — 25 December 2026

Extended `offlineRecoveryCrypto.test.mjs` to include a synthetic recovery record version in the label binding and two additional cases. Both enrollment and release reject omitted/default and explicit zero-length OAEP labels with WebCrypto OperationError. Both reject changed partition, record ID and record version; release rejects the enrollment-purpose label and a different private key. Each new case also proves the valid release still decrypts the original synthetic operation using a non-extractable recovered DEK. The fixture is a development profile only, not a standardized production wire encoding or proof of a cloud provider's behavior, server authorization, or trusted boundary. No provider calls took place.

Local Node 25.6.0 execution: 3/3 recovery profile tests and 8/8 browser gate self-tests passed (11/11 total, zero skipped/failed); pinned Acorn 8.15.0 syntax-aware method checker: 2 changed JS files, 30 functions, zero violations. Minimum required recovery test count raised from 1 to 3 in `deploy/check-offline-browser-gate.mjs`; the complete combined CI gate remains required and was not executed locally for this change. Previous documentation-only CI 51695026604 still running at observation. No clinical or production data, real escrow enrollment, contributor branch modification or protected branch merge. Formal P03 acceptance still 5/8; R04 pending.
