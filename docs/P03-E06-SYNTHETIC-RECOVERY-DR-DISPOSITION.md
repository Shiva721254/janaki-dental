# P03 E06 — Amended Disposition of Design Blockers DR-01 through DR-07 (Rev 2 — Synthetic-Only Validation Design)

- **Date:** 25 December 2026 | **Project:** Janaki Dental Clinic (`JDC-REV-012` / `ADR-06` / `ADR-09` / `SS-STD-001 v1.0`)
- **Prior Review Addressed:** `review/p03-e06-dr-independent-review-20261225` @ `eaca391d3dcd8b4f7f777ac60d5c9dab2fda8185` (`docs/P03-E06-DR-INDEPENDENT-DISPOSITION-REVIEW.md`, verdict: HOLD)
- **Unified P03 Baseline:** `feature/p03-patients-catalogue-appointments-offline` @ `a9b4d4eb39fa95f3c83b2c27d2ef64377011417f`
- **Status:** **Documentation-Only Amended Design Proposal (Rev 2).** No synthetic recovery harness, release path, public endpoint, or production provider is implemented. Implementation remains **HELD** pending qualified cryptographic/security review and explicit owner authorization.

---

## 1. Point-by-Point Response to Independent Review (`eaca391`)

| ID | Prior Verdict | Root Cause Identified in Review | Rev 2 Remediation Summary |
| --- | --- | --- | --- |
| **DR-01** | Conditional / Open | Active/superseded/revoked escrow, challenge/evidence consumption, and grant freshness/consumption were not unified; persisted grant is not proof of unused current authority. | Unified six-stage append-only authority state machine with explicit `active`/`superseded`/`revoked` escrow tables, 30s grant freshness TTL, and single-use `release_execution` consumption re-verified at actual release. |
| **DR-02** | **Blocking** | Companion signing key did not prove possession of the recipient decryption private key; OAEP labels alone did not prove escrowed DEK matches original vault. | **Removed custom companion signing protocol.** Uses standard RSA-OAEP-256 confidentiality (no custom POP) + client-side authenticated vault key-check tag & real `sealed_outbox` AEAD decryption for continuity; explicit browser assurance limits & mandatory qualified crypto review gate. |
| **DR-03** | **Blocking** | Diagram did not explain how normal API stays unchanged/unavailable while synthetic grant/rewrap runs; unsupported universal zeroization claim. | Defined isolated test-only host (`tests/Janaki.RecoveryValidation.Host`, zero `src/*` references, excluded from Docker/deploy), distinct DB roles, and honest bounded-memory handling (no universal GC zeroization claim). |
| **DR-04** | **Blocking** | Grant commit and rewrap effect are separate operations; authority freshness & one-time use were not re-established at actual material release. | Added second release-boundary PG18 transaction (`pg_advisory_xact_lock(grant_id)` + `FOR SHARE` row locks + `clock_timestamp()` + unique `release_execution(grant_id)` + durable audit) **before** OAEP unwrap→rewrap. |
| **DR-05** | **Blocking** | Conflated lost response with `failed_aborted`; needed explicit uncertain-outcome resolution policy without claiming DB uniqueness gives exactly-once external effects. | Defined explicit `outcome_uncertain` state, rate-limited fresh-challenge resolution (never replaying consumed grant), atomic Web-Lock IndexedDB rekey after decryption check, and explicit crash/interruption preservation rules. |
| **DR-06** | Conditional / Open | Blocked-device negative and eligible positive must be separated without weakening device revocation rules; must prove full persisted PG18 & sealed outbox outcome. | Separated into distinct Fixtures A (eligible positive), B (blocked device negative), and C (revoked/race/uncertain negatives) with raw ciphertext SHA-256, ES256 receipt, PG18 row version, and `sync_operation_log` assertions. |
| **DR-07** | Accepted constraint | Preserved verbatim: synthetic pass never establishes production KMS/HSM readiness or physical device durability. | Preserved unchanged; default provider stays unavailable; `V16`, `V18`, `OP-02`, `OFF-02`, `OFF-05`, restore drills, and breached-password screening remain explicitly open. |

---

## 2. Detailed Amended Specifications (`DR-01`–`DR-07`)

### `DR-01` — Unambiguous Authority Lifecycle
- **Escrow State Model (Append-Only):**
  - `active_escrow` (immutable enrollment record: `escrow_id`, `version`, `account_id`, `device_id`, `partition`, `wrapping_key_id`, `wrapped_dek_b64`, `device_credential_version`, `enrolled_roles`, `enrolled_utc`).
  - `escrow_supersession` (`superseded_escrow_id` UNIQUE, `replacement_escrow_id`, `superseded_utc`) and `escrow_revocation` (`escrow_id` UNIQUE, `reason_code`, `revoked_utc`).
  - An escrow is **eligible** if and only if it has no row in `escrow_supersession` and no row in `escrow_revocation`, and matches `(account_id, device_id, partition)`.
- **Challenge, Step-Up, Grant, and Consumption Linkage:**
  - `recovery_challenge` (`0004`, TTL `<= 2m`, unique consumption) → `step_up_evidence` (`0006`, TTL `<= 1m`, fresh TOTP only, unique per challenge) → `committed_release_grant` (TTL `<= 30s`, unique per challenge, bound to exact `escrow_id`, `version`, `step_up_evidence_id`, `recipient_thumbprint`) → `release_execution` (unique per `grant_id`, marking actual one-time consumption at the release boundary).
- **Non-Authority Invariants:**
  - `0005` (`enrollment_intent`) and `0007` (`candidate_reservation`) **never** grant release authority.
  - A persisted `committed_release_grant` row is **never** proof of unused current authority by itself; unused status (`NOT EXISTS release_execution`), 30s freshness, and live principal/device/session state MUST be re-verified at actual material release (`DR-04`).

### `DR-02` — Cryptographic Assurance Requirements (No Custom Protocol)
- **No Custom Possession-Proof Protocol:** The prior companion-signing-key proposal is **withdrawn**. A separate signing key cannot prove possession of an RSA-OAEP decryption private key, and no custom cryptographic protocol will be invented to satisfy tests.
- **Recipient Confidentiality (Standard RFC 8017 RSA-OAEP-256):**
  - The browser generates a fresh ephemeral non-extractable RSA-OAEP-256 keypair (`modulusLength: 2048` or `3072`, `SHA-256`, `extractable: false`) in WebCrypto and submits its SPKI public key over authenticated HTTPS (cookie + CSRF + live MFA session).
  - The isolated test-only recovery boundary wraps the recovered DEK exclusively to that verified SPKI using `RSA-OAEP-SHA256` with context label:
    `janaki|v1|release|<grantId>|<challengeId>|<escrowId>|v<version>|<accountId>|<deviceId>|<partition>|<recipientThumbprint>`
  - Confidentiality holds by standard RSA-OAEP-256 security: any party lacking the matching ephemeral private key cannot recover the DEK.
- **Enrollment-to-Vault Continuity (Client-Verified AEAD):**
  - At initial provisioning, the client wraps the vault DEK under the public escrow wrapping key with label `janaki|v1|escrow|<escrowId>|v<version>|<accountId>|<deviceId>|<partition>` and stores a domain-separated AES-256-GCM **key-verification tag** (`kcv_ciphertext`, AAD `janaki|v1|kcv|<escrowId>|v<version>|<accountId>|<deviceId>|<partition>`) alongside the local partition metadata.
  - **Explicit Assurance Limitation:** Because the server never holds the plaintext DEK, the server **cannot** verify at enrollment time that an uploaded escrow ciphertext matches the client's local IndexedDB DEK, nor does this browser-only flow provide hardware-rooted attestation (TPM/WebAuthn). Continuity is cryptographically proven on the client upon recovery when the unwrapped non-extractable DEK authenticates both the `kcv_ciphertext` and the preserved `sealed_outbox` AES-GCM record (whose AAD binds `operationId`, `authorAccountId`, `deviceId`, `partition`, `expectedRowVersion`, `createdUtcMs`).
- **Mandatory Gate:** Independent qualified cryptographic/security review of these exact primitives, OAEP labels, and documented assurance limits is required prior to implementation authorization.

### `DR-03` — Isolated Test-Only Host, Build/Package Boundaries & Memory Handling
- **Normal Runtime Unchanged & Unavailable:**
  - `src/Janaki.Clinic.Api`, `src/Janaki.Infrastructure`, and `src/Janaki.Modules.Access` contain **zero** synthetic recovery providers, **zero** test-only recovery routes, and **zero** DI overrides. `UnavailableOfflineRecoveryEscrowProvider` remains unconditionally registered in all environments (`Development`, `Staging`, `Production`).
- **Isolated Test Host Architecture:**
  ```mermaid
  flowchart TB
    subgraph ProdSrc["src/* (Production / Deployable Artifacts — UNCHANGED)"]
      Api["Janaki.Clinic.Api\nUnavailableOfflineRecoveryEscrowProvider\nZero recovery release routes"]
    end
    subgraph TestOnly["tests/Janaki.RecoveryValidation.Host (Test-Only Assembly — Never Deployed)"]
      TestHost["Isolated Test WebApplicationFactory / Kestrel Host\nMounts /test-only/synthetic-recovery/* ONLY in test process\nEnforces real Clinic Cookie + CSRF + TOTP + PG18"]
      TestProvider["Isolated Synthetic Recovery Boundary Process\nEphemeral in-memory synthetic RSA-OAEP-256 escrow key\nIndependently queries PG18 release_execution + audit"]
    end
    Pg["Disposable Synthetic PostgreSQL 18\njanaki_clinic_app: SELECT/INSERT only on ledgers\njanaki_recovery_test: SELECT/INSERT on release_execution"]
    Browser["Headless Chromium (Synthetic Data Only)\nNon-extractable WebCrypto DEK for vault ops"]
    Browser -->|"HTTPS + Cookie + CSRF + TOTP"| TestHost
    TestHost -->|"Grant Tx"| Pg
    TestHost -->|"Invoke Rewrap(grantId, spki)"| TestProvider
    TestProvider -->|"Re-verify Authority + Consume Grant + Audit"| Pg
  ```
- **Enforced Build/Package Boundaries:**
  - `tests/Janaki.RecoveryValidation.Host` is excluded from `Dockerfile*`, `docker-compose*.yml`, and `dotnet publish src/*`.
  - Architecture test (`Janaki.Architecture.Tests`) fails closed if any `src/*` assembly references `Janaki.RecoveryValidation.*` or any non-unavailable `IOfflineRecoveryEscrowProvider`.
- **Honest Memory Handling (No Universal Zeroization Claim):**
  - The browser client uses non-extractable WebCrypto `CryptoKey` objects for all local vault encryption/decryption (export occurs only transiently if required at initial synthetic enrollment or via `SubtleCrypto.wrapKey` directly without exporting raw bytes to JS heap!).
  - Inside the isolated test-only recovery process, raw DEK bytes exist only for synthetic disposable test keys during OAEP unwrap→rewrap; `CryptographicOperations.ZeroMemory` is applied to local buffers on a best-effort basis, while explicitly acknowledging that managed runtimes (.NET/V8) do not guarantee universal physical RAM zeroization. Raw key material is never returned to HTTP controllers, logged, or persisted to PostgreSQL.

### `DR-04` — Release-Boundary Authorization, Freshness & Concurrency Contract
- A `grantId` is **never** treated as authorization.
- At actual material release, the isolated test-only recovery boundary executes a **dedicated PostgreSQL 18 transaction**:
  1. Acquires `pg_advisory_xact_lock` on `grant_id`.
  2. Locks `committed_release_grant`, `active_escrow`, `recovery_challenge`, `step_up_evidence`, `access.account`, `access.device`, and `access.session` `FOR SHARE`.
  3. Verifies against database `clock_timestamp()`:
     - Grant exists, `clock_timestamp() < grant_expires_utc` (max 30s window), and **no** `release_execution` row exists for `grant_id`.
     - Escrow is still active (no `escrow_supersession` or `escrow_revocation` row).
     - Account is active with unchanged `security_stamp`; device is active, **`is_blocked = false`**, and unchanged `credential_version`; session is active and unrevoked; roles are unchanged and permitted for `reception_schedule`.
     - `recipient_thumbprint` matches the SHA-256 of the submitted SPKI.
  4. Atomically inserts `release_execution(grant_id UNIQUE, status='executing', executed_utc)` AND `access.activity` (`offline_recovery.release_executed`, UUIDs only).
  5. Commits the consumption + audit transaction **before** calling OAEP unwrap→rewrap.
- **Fail-Closed Guarantee:** Any revocation, device block, role change, expiry, concurrent race loser, or audit/DB error occurring **between** grant commit and release execution rolls back the transaction, releases **zero** key material, and records an audited denial (`offline_recovery.release_denied`, UUIDs only).

### `DR-05` — Explicit Uncertain Outcome, Interruption & Local Rekey Policy
- **Explicit Outcome States (No False `failed_aborted` on Ambiguity):**
  - `failed_before_release`: Rejected or failed prior to committing `release_execution` / invoking rewrap. Zero key material released.
  - `outcome_uncertain`: `release_execution` committed and rewrap was invoked, but network delivery, server response, or client completion was interrupted/timed out. **Never** recorded as `failed_aborted` and **never** reported as success.
  - `delivered_confirmed`: Rewrap returned recipient-wrapped DEK, client verified decryption & completed atomic local rekey.
- **No Exactly-Once External-Effect Overclaim:** Database uniqueness on `release_execution(grant_id)` prevents duplicate release of the *same* grant, but does not make HTTP delivery + client storage atomic.
- **Uncertain-Outcome Resolution & Rate Limiting:**
  - Consumed grants are **never** replayed.
  - To recover after `outcome_uncertain`, the user must initiate a **brand-new** challenge + fresh TOTP step-up + fresh ephemeral recipient keypair; the new grant links `prior_uncertain_execution_id` (UUID only) in audit logs, and a strict rate limit (max **3** `release_execution` rows per `(account_id, device_id)` per rolling 24 hours) prevents abuse via repeated induced timeouts.
- **Atomic Client Rekey & Crash Preservation:**
  1. Client unwraps recipient-wrapped DEK via `SubtleCrypto.unwrapKey(..., extractable: false)`.
  2. Client verifies `kcv_ciphertext` AND decrypts at least one preserved `sealed_outbox` record in memory (failing closed if decryption fails).
  3. Inside the canonical Web Lock (`navigator.locks`), client re-wraps the local partition DEK under the user's new PBKDF2 KEK and resets `failedUnlockCount = 0` in a **single IndexedDB `readwrite` transaction**.
  4. If the browser crashes or power fails before step 3 commits, `sealed_outbox` ciphertext remains untouched and the vault remains locked (`recovery_key_required`).

### `DR-06` — Separated Positive & Negative Acceptance Fixtures (`WP06-AT-04` & `WP06-AT-12`)
The detailed `docs/P03-WP06-OFFLINE-ACCEPTANCE-MATRIX.md` remains controlling. When later authorized, all fixtures run against **real PostgreSQL 18 + real HTTPS test host + real Blazor WASM + real Chromium** with **zero skipped tests**:
- **Fixture A — Eligible Positive (`WP06-AT-04` positive + `WP06-AT-12` post-lockout reconciliation):**
  - Synthetic Receptionist on active registered device `WP08-DESK-A` (`is_blocked = false`).
  - Provision vault + enroll synthetic escrow → go offline → edit synthetic patient (`SYN-REC-01`, exact `operationId`, `expectedRowVersion = "1"`, exact synthetic payload) → record SHA-256 of raw `sealed_outbox` ciphertext → trigger 5 consecutive failed local unlocks → verify both tabs clear keys, local wrapped key erased, 6th valid PIN denied, reload preserves exact ciphertext SHA-256 → complete online login + MFA + challenge + fresh TOTP step-up + synthetic recovery release → atomic local rekey → decrypt original `operationId` → click `Sync Pending Now` → verify valid ES256 signed receipt → **assert actual PG18 `patients.patient` row at `row_version = 2` with exact payload, `access.sync_operation_log` row committed, `access.activity` audit rows (UUIDs only), and `sealed_outbox` status = `accepted` persisted across reload**.
- **Fixture B — Blocked-Device Negative (`WP06-AT-04` negative, Separate Device):**
  - Separate synthetic registered device `WP08-DESK-B` blocked via real administrative revocation (`is_blocked = true`; never weakens or reactivates `WP08-DESK-A`).
  - Attempt recovery → assert `403 Forbidden`, audited denial in `access.activity`, **0** calls to rewrap boundary, and preserved `sealed_outbox` ciphertext.
- **Fixture C — Stale Authority, Race & Uncertain-Delivery Negatives:**
  - (C1) Revoke session *between* grant commit and release execution → assert denial + `0` key release.
  - (C2) Two concurrent release requests for the same `grant_id` → assert at most 1 succeeds, loser denied & audited.
  - (C3) Expired grant (`> 30s`) or expired step-up (`> 1m`) → assert denial + `0` key release.
  - (C4) Tampered OAEP label or wrong recipient key → assert WebCrypto unwrap fails, vault stays locked, ciphertext SHA-256 unchanged.
  - (C5) Dropped HTTP response after `release_execution` commit (`outcome_uncertain`) → assert vault stays locked, ciphertext SHA-256 unchanged, replay of consumed `grant_id` denied, and fresh challenge/TOTP within rate limit succeeds cleanly.

### `DR-07` — Synthetic vs. Production Separation (Preserved Unchanged)
- Accepted as a hard design constraint. Passing Fixtures A–C validates **only** the bounded synthetic protocol, authorization, and continuity scope for `WP06-AT-04` and post-lockout `WP06-AT-12`.
- Default runtime provider remains `UnavailableOfflineRecoveryEscrowProvider`.
- **`V16`**, **`V18`**, **`OP-02`**, **`OFF-02`**, **`OFF-05`**, production KMS/HSM provider approval, backup/restore drills, breached-password screening, and P00 proof-server analyzer cleanup remain **explicitly open**.

---

## 3. Next Gate
- **Status:** Documentation-only Rev 2 ready for independent qualified security/cryptographic review.
- **Implementation:** **HELD** until independent review passes and the owner grants explicit separate implementation authorization.
