# P03 E06 — Formal Disposition of Design Blockers DR-01 through DR-07 (Synthetic-Only Validation Design)

- **Date:** 25 December 2026 | **Project:** Janaki Dental Clinic (`JDC-REV-012` / `ADR-06` / `ADR-09` / `SS-STD-001 v1.0`)
- **Review Baseline:** `review/p03-e06-synthetic-recovery-security-design` @ `beddcbfba7a042f5f76934fdd1b551319d10a475`
- **Unified P03 Baseline:** `feature/p03-patients-catalogue-appointments-offline` @ `a9b4d4eb39fa95f3c83b2c27d2ef64377011417f` (CI `51809138960` green)
- **Status:** **Design & Security Disposition Proposal ONLY** — no release-path implementation, no public endpoint, no production recovery provider activation, no `develop`/`main` merge. Separate implementation authorization is required after independent security sign-off.

---

## 1. Scope & Non-Goals

- **In Scope (Synthetic Validation Only):** An isolated, disposable, test-only validation harness proving `WP06-AT-04` and post-lockout `WP06-AT-12` end-to-end against real PostgreSQL 18 + real Clinic API + real Chromium WebCrypto for the original eligible account, original non-blocked registered device, and non-clinical `reception_schedule` partition.
- **Explicitly Out of Scope:** Production KMS/HSM provider selection or activation, replacement-device recovery, administrator override recovery, clinical/billing partitions, cloud provisioning, real patient data, `OFF-02`, `OFF-05`, `V16`, `V18`, and `OP-02`.

---

## 2. Formal Disposition of `DR-01`–`DR-07`

### `DR-01` — Authority Lifecycle & Separation from Candidate Reservation
- **Problem:** A candidate reservation (`0007_offline_recovery_candidate_reservation.sql`) is not a committed release grant; active enrollment, release authorization, and audit semantics must be strictly separated.
- **Disposition:** Define a strict six-state append-only lifecycle where each transition requires a committed, audited predecessor row and never accepts caller-constructed IDs as proof:
  1. `enrollment_intent` (`0005`, existing) — user intent only; zero key material.
  2. `active_escrow` (new test-only/candidate table) — immutable `(escrow_id, version, account_id, device_id, partition, wrapping_key_id, wrapped_dek_b64, device_credential_version, enrolled_roles, enrolled_utc)` activated only after verifying live session + enrollment proof; previous versions superseded atomically.
  3. `recovery_challenge` (`0004`, existing) — bounded 2-minute TTL, bound to `(escrow_id, version, account_id, device_id, partition, session_id, recipient_thumbprint)`.
  4. `step_up_evidence` (`0006`, existing) — single-use fresh TOTP step-up bound to challenge + live `device_credential_version` + hashed `account_security_stamp`.
  5. `committed_release_grant` (new append-only ledger) — written in one PostgreSQL transaction alongside `access.activity` audit (`offline_recovery.release_granted`) **only** after verifying active `active_escrow`, unconsumed `recovery_challenge`, unconsumed `step_up_evidence`, live session/account/device/roles, and acquiring a challenge-scoped advisory lock.
  6. `release_outcome` (append-only) — records `rewrapped` or `failed_aborted` (UUIDs/codes only, zero key material).
- **Invariant:** The synthetic recovery boundary accepts ONLY a server-queried `committed_release_grant` row verified against the database, never a `0007` candidate reservation ID or HTTP request payload.

### `DR-02` — Enrollment-to-Vault Authenticity & Recipient Key Possession
- **Problem:** Client assertions or plain identifiers do not prove that an enrolled escrow ciphertext belongs to the local vault or that the caller possesses the recipient private key.
- **Disposition:**
  - **Enrollment Authenticity:** During initial online vault provisioning, the client generates the non-extractable local DEK (or extractable-once-at-provision only for immediate RSA-OAEP-256 wrap under the server's public `OfflineRecoveryWrappingKeyDescriptor`, then immediately re-imported as `extractable: false` for runtime use). The OAEP label binds the exact context:
    `janaki|v1|escrow|<escrowId>|v<version>|<accountId>|<deviceId>|<partition>`
  - **Recipient Possession Proof (Challenge-Response):** Before `committed_release_grant` is issued, the client generates a fresh ephemeral non-extractable RSA-OAEP-256 decryption keypair (and companion ephemeral ECDSA P-256 signing keypair OR RSA-PSS proof key bound to the recipient SPKI thumbprint), and signs the server-issued `challenge_id || nonce || recipient_thumbprint || account_id || device_id` using WebCrypto. The server verifies the signature against the exact submitted SPKI before recording `committed_release_grant`.
  - **Rewrap Binding:** The trusted boundary unwraps the escrow DEK with the exact escrow OAEP label and immediately rewraps it to the verified recipient public key with the release OAEP label:
    `janaki|v1|release|<grantId>|<challengeId>|<escrowId>|v<version>|<accountId>|<deviceId>|<partition>|<recipientThumbprint>`
  - **Assurance Limit (Explicitly Documented):** In a browser-resident PWA without hardware attestation (WebAuthn/TPM), this proves possession of the ephemeral browser keypair and live MFA/session/device credential, not hardware-rooted attestation.

### `DR-03` — Trust Boundary & Privilege Isolation
- **Problem:** Normal clinic runtime, API controllers, and logs must never see plaintext DEK bytes or inherit test-only recovery wiring.
- **Disposition:**
  ```mermaid
  flowchart LR
    Browser["Browser PWA (WebCrypto)\nEphemeral Recipient Keypair\nNon-Extractable DEK"] -->|"HTTPS + Cookie + CSRF + TOTP"| Api["Janaki.Clinic.Api\nNormal Runtime:\nUnavailableOfflineRecoveryEscrowProvider"]
    Api -->|"Committed PG18 Tx\n(Grant + Audit)"| Pg["PostgreSQL 18\nAppend-Only Ledgers\n(SELECT/INSERT only)"]
    TestBoundary["Isolated Test-Only Recovery Process\n(Separate Assembly / Process)\nHolds Ephemeral Synthetic Escrow Key"] -->|"Independently Queries\nCommitted Grant in PG18"| Pg
    Api -.->|"Test-Only Profile Only:\nOpaque Rewrap Call (GrantId)"| TestBoundary
  ```
  - **Hard Compile/Runtime Isolation:** The synthetic test-only recovery provider lives in a **separate test assembly** (`tests/Janaki.Integration.Tests` or `tests/Janaki.RecoveryValidation.Harness`), **never** referenced by `Janaki.Clinic.Api.csproj` or `Janaki.Infrastructure.csproj`.
  - **Normal Runtime Guarantee:** Default DI in `Janaki.Clinic.Api` unconditionally registers `UnavailableOfflineRecoveryEscrowProvider` in all environments (`Development`, `Staging`, `Production`); an automated architecture test asserts zero reference from `src/*` to any synthetic recovery provider.
  - **Zero Key Exposure:** Plaintext DEK bytes exist only transiently inside the isolated test-only recovery process during OAEP unwrap→rewrap, are zeroized immediately, and are never returned to `Janaki.Clinic.Api`, logged, or written to PG18.

### `DR-04` — Release-Boundary Authorization, Revocation & Concurrency
- **Problem:** Revoked sessions, blocked devices, role reductions, expired step-up evidence, and concurrent release requests must all fail closed at the actual release boundary.
- **Disposition:**
  - The grant transaction acquires `pg_advisory_xact_lock` on `challenge_id`, locks `access.account`, `access.device`, and `access.session` `FOR SHARE`, and re-verifies against `clock_timestamp()` (database clock, never client clock):
    1. Account active & `security_stamp` unchanged since challenge/step-up.
    2. Registered device active, **not blocked** (`is_blocked = false`), and `credential_version` unchanged.
    3. Session active, not revoked, within idle/absolute TTL.
    4. Exact role set unchanged and permitted for `reception_schedule` (`appointments.read` present).
    5. Challenge unconsumed & unexpired (`< 2m`), step-up evidence unconsumed & unexpired (`< 1m`).
  - Unique constraint on `committed_release_grant(challenge_id)` guarantees **at most one winner** under concurrent racing requests; all losers receive deterministic denial (`409` / `403`) with zero key release and audited denial (`offline_recovery.release_denied`, UUIDs only).
  - Blocked device (`WP06-AT-04` negative) returns `403 Forbidden`, writes an audit row, and never invokes the rewrap boundary.

### `DR-05` — Ambiguous External-Effect & Failure/Rollback Semantics
- **Problem:** External rewrap or network delivery failure after DB commit can leave ambiguous state; blind retry must not release a second key or report false success.
- **Disposition:**
  - **Commit-Before-Rewrap:** `committed_release_grant` + `access.activity` audit commit **before** invoking the isolated rewrap boundary. If the DB transaction fails or rolls back, the rewrap boundary is never called, the local vault stays locked, and pending ciphertext remains untouched.
  - **Single-Use Grant / No Blind Retry:** If the rewrap boundary is unavailable, errors, or the HTTP response drops in transit:
    - The grant is **consumed** (never blindly replayed); a `release_outcome = failed_aborted` audit row is appended if reachable.
    - The client keeps the local vault locked, preserves raw `sealed_outbox` ciphertext byte-for-byte, displays an explicit failure banner, and requires a **new** challenge + fresh TOTP step-up to retry.
  - **Zero Partial Rekey:** The client replaces the local `key_partitions` wrapped DEK **only after** successfully unwrapping the recipient-protected DEK, verifying it can decrypt at least one existing `sealed_outbox` entry (or verifying a partition key-check tag) inside the canonical Web Lock, and re-wrapping under the new user KEK atomically in one IndexedDB transaction.

### `DR-06` — End-to-End `WP06-AT-04` & `WP06-AT-12` Continuity Trace
- **Problem:** Evidence must prove the original sealed pending operation survives lockout and reconciles end-to-end, not merely that a count equals 1.
- **Disposition — Mandatory Synthetic E2E Verification Sequence (Once Implementation Approved):**
  1. **Enroll & Queue:** Authenticated synthetic Receptionist (`WP08-DESK-01`) provisions vault + enrolls synthetic escrow, goes offline, edits synthetic patient (`SYN-REC-01`, exact `operationId`, `expectedRowVersion = "1"`, payload `"Recovered after 5-failure lockout"`). Capture raw IndexedDB ciphertext hash.
  2. **5-Failure Lockout (`WP06-AT-12`):** Submit 5 wrong local passphrases -> verify both tabs clear keys, local wrapped credential is erased, 6th valid passphrase is denied, and raw `sealed_outbox` ciphertext hash is byte-for-byte identical after reload.
  3. **Blocked-Device Negative (`WP06-AT-04`):** Attempt recovery from a blocked device -> verify `403 Forbidden`, audited denial in `access.activity`, zero rewrap invocation, and ciphertext untouched.
  4. **Authorized Synthetic Recovery (`WP06-AT-04` + `WP06-AT-12`):** On original eligible non-blocked device: online login + MFA -> request challenge -> complete fresh TOTP step-up + recipient possession proof -> receive recipient-wrapped DEK from isolated test-only boundary -> unwrap to non-extractable DEK -> rewrap under new local KEK -> decrypt original `operationId` -> click `Sync Pending Now` -> verify `POST /api/v1/sync/operations` returns valid ES256 signed receipt -> PG18 patient updated to `rowVersion = 2` with `"Recovered after 5-failure lockout"`, and `sealed_outbox` transitions to `accepted`!
  5. **Negative Controls:** Concurrent duplicate grant race (exactly 1 succeeds), expired challenge/step-up, revoked session, tampered OAEP label, provider-unavailable failure (vault stays locked, ciphertext preserved).

### `DR-07` — Explicit Synthetic vs. Production Separation
- **Problem:** Synthetic validation must never be represented as production KMS/HSM readiness or physical device durability.
- **Disposition:**
  - Passing the synthetic harness closes **only** protocol/authorization/continuity verification (`WP06-AT-04` & `WP06-AT-12` synthetic scope).
  - The following remain **explicitly open** until independently evidenced: production KMS/HSM provider selection & written verification (`OP-02`), key rotation & restore drills, `V16` (clinic role confirmation), `V18` (Kathmandu–EU connectivity/shared-device measurements), `OFF-02` (installed-PWA persistence), and `OFF-05` (physical OS reboot durability).

---

## 3. Approval Gate

- **Implementation Status:** **NOT STARTED** (docs-only disposition).
- **Next Gate:** Independent security review of `DR-01`–`DR-07` by ChatGPT / qualified reviewer, followed by explicit owner authorization before implementing the isolated test-only synthetic recovery validation harness.
