# P03 — Implementation Plan (Patients, Treatment Catalogue, Appointments & Role-Partitioned Offline Workflows)

- **Status:** Amended per `JDC-REV-009` — planning only; submitted for separate architect & owner approval (**do not start P03 implementation until PR #3 is merged and P03 is formally approved**).
- **Baseline:** `JDC-ARCH-001` rev 1.0 (`ADR-01`–`ADR-12`), `SS-STD-001 v1.0` (`5fcd88a646e4b869c2d71b426580175b7aa2eee9`), P01 foundation, P02 Identity/Access/Audit.
- **Scope Guardrail:** Planning document only. Zero P03 application code, zero real patient data, zero deployment.

---

## 1. P03 vs P04 Scope Separation (`JDC-REV-009` §10)
- **In scope for P03:** `Patients` demographic/contact records, `Catalogue` treatment definitions and NPR fees, `Appointments` scheduling & PostgreSQL 18 `btree_gist` chair collision prevention, and the **role-partitioned encrypted offline foundation** for reception/schedule data (`patients`, `catalogue`, `appointments`).
- **Strictly deferred to P04 (out of P03 scope):** `Clinical` dental charting, clinical notes, prescriptions, X-ray/photo attachments, and `Billing` invoicing/payments/reversals/discounts. No `clinical.*` or `billing.*` business tables or clinical UI are implemented in P03.

## 2. Patients Module (`Janaki.Modules.Patients` — `patients` schema)
- **Aggregate & schema:** `patients.patient` (`patient_id` UUID PK, `clinic_number` unique, `full_name`, `phone`, `date_of_birth`, `notes_non_clinical`, `is_active`, `row_version` BIGINT optimistic concurrency token, `created_utc`, `updated_utc`).
- **Search & duplicate detection:** Exact phone + normalized name search; server-side duplicate warning; zero clinical diagnosis data in `patients` schema.
- **Read AND write auditing (`JDC-REV-009` §8):** Both patient record modifications (`patient.create/update/deactivate`) **and** patient record access (`patient.read`, `patient.search`) MUST be recorded in `IActivityAuditPort` (`access.activity`) with UUIDs only (zero patient names or phones in technical logs).
- **Cross-module contract:** Exposes `IPatientSummaryPort` in `Janaki.Contracts`.

## 3. Treatment Catalogue Module (`Janaki.Modules.Catalogue` — `catalogue` schema)
- **Aggregate & schema:** `catalogue.treatment` (`treatment_id` UUID PK, `code` unique, `name`, `default_duration_minutes`, `default_fee_npr` NUMERIC(12,2) exact decimal, `is_active`, `row_version` BIGINT).
- **Price & lifecycle rules:** Exact `decimal` NPR pricing; deactivation hides treatment from new bookings while preserving historical references.
- **Cross-module contract:** Exposes `ITreatmentCataloguePort` in `Janaki.Contracts`.

## 4. Appointments & Chair Collision Prevention (`Janaki.Modules.Appointments` — `appointments` schema)
- **Aggregate & schema:** `appointments.appointment` (`appointment_id` UUID PK, `patient_id` UUID, `dentist_account_id` UUID, `treatment_id` UUID NULL, `chair_number` INT > 0, `start_utc` TIMESTAMPTZ, `end_utc` TIMESTAMPTZ, `status`, `row_version` BIGINT).
- **PostgreSQL 18 `btree_gist` exclusion constraint:** Non-overlapping `[start_utc, end_utc)` per `chair_number` WHERE `status NOT IN ('cancelled', 'no_show')` (`23P01` mapped to `409 Conflict` with visible conflict payload).
- **Time-zone discipline:** UTC `TIMESTAMPTZ` storage; clinic day boundaries computed via `IClinicClock` (`Asia/Kathmandu`, UTC+05:45).

## 5. Role-Partitioned Encrypted Offline Workflows & Sync Protocol (`JDC-REV-009` §1–§7 & `JDC-REV-010`)
1. **Seven-day encrypted offline retention, bounded unlock & multi-tab locking (`ADR-05`, `N9`):**
   - Clinic PWA stores at most a **7-day rolling window** of encrypted local schedule/patient-contact records in IndexedDB.
   - **Retention expiry during active offline use:** Read-cache entries older than 7 days are purged automatically on startup, unlock, and background tick; **unsynced outbox items are NEVER silently discarded on 7-day read-cache expiry** — instead they remain locked in the encrypted outbox with a visible "Sync Required — Offline Window Expired" banner blocking new offline writes until online reconciliation completes.
   - **Bounded local unlock validity:** 10-minute idle screen lock clears decrypted in-memory keys; local offline PIN/passphrase unlock is bounded to a maximum offline window (e.g., 12 hours / 7 days pending `V18`) requiring online server re-authentication once expired.
   - **Multi-tab coordination:** IndexedDB outbox writes, key unlock/lock transitions, and sync flushes are coordinated across browser tabs using the Web Locks API (`navigator.locks`) so two tabs cannot corrupt outbox sequence or leave one tab unlocked after another locks/switches accounts.
2. **Role-separated keys, KEK parameters, rotation & controlled recovery (`ADR-06`, `ADR-09`):**
   - Separate IndexedDB key partitions per role domain (`reception_schedule_key` vs future `clinical_key` in P04); receptionist accounts NEVER receive or wrap clinical keys.
   - **KEK parameters & rotation:** Per-user/per-device KEK derived via WebCrypto PBKDF2-HMAC-SHA256 (`>= 310,000` iterations, 128-bit random salt) wrapping AES-256-GCM DEKs; key rotation re-wraps DEKs on password change or device reactivation; controlled recovery requires authenticated server-side verification on a non-blocked registered device and is audited in `access.activity`.
3. **Encrypted durable outbox & authenticated synchronization receipts:**
   - Offline writes are persisted in an encrypted IndexedDB outbox with immutable `operation_id` (UUID), `expected_row_version`, and retry metadata.
   - **Receipt authenticity & replay binding:** Server issues HMAC-SHA256 signed (using server key separated from client keys) synchronization receipts (`sync_receipt_id`, `operation_id`, `actor_account_id`, `device_id`, `outcome`, `server_row_version`, `occurred_utc`, `signature`) bound to the original author and device so clients can verify receipt authenticity and cannot forge or cross-user replay receipts.
4. **Account switching, device revocation & explicit offline limitations:**
   - Switching accounts immediately wipes prior in-memory keys, revokes prior server session (`JDC-SEC-003`), and isolates outbox items by `author_account_id` (recording both `actor_account_id` and `transmitting_account_id` in audit).
   - Blocked devices (`access.registered_device.is_blocked = true`) are immediately denied `/api/v1/offline-copy`, `/api/v1/sync/operations`, and recovery-key release (`403 Forbidden`).
   - **Explicit offline limitations:** Browser storage eviction (`OFF-02`), sudden power loss, and OS-reboot durability (`OFF-05`) are explicitly tested as failure/recovery scenarios without claiming browser guarantees beyond host OS/browser persistence limits.
5. **Canonical server-computed payload hashing (`JDC-REV-010`):**
   - Server computes canonical SHA-256 over a deterministic UTF-8 JSON representation (sorted keys, normalized strings/UTC ISO-8601 instants, exact decimal strings) covering: `operation_type`, `resource_id`, `expected_row_version`, `actor_account_id`, and normalized payload fields.
   - Same `operation_id` + mismatched canonical hash → rejected (`409 Conflict`, `payload_hash_mismatch`) and audited.
6. **Atomic module-owned transactions & contract coordination (`JDC-REV-010`):**
   - Each module owns its schema (`patients.*`, `appointments.*`, `access.*`) and NEVER accesses another module's tables directly.
   - Cross-module atomic persistence (business mutation + `sync_operation_log` + `access.activity` audit) is coordinated via an explicit `Janaki.Contracts` unit-of-work / transaction-scope port (`IClinicTransactionScope` implemented in `Janaki.Infrastructure` over the shared `NpgsqlTransaction`) so the business write, sync record, and audit entry commit or roll back atomically without breaking module isolation.
7. **Authorization checks BEFORE idempotent replay responses & read auditing:**
   - Every `/api/v1/sync/operations` request validates live session, device status, original author/device binding, and current server-side permissions **before** consulting `sync_operation_log` for idempotent replay.
   - All patient read paths — including `GET /api/v1/patients/{id}`, `GET /api/v1/patients?search=...`, and `GET /api/v1/offline-copy` — record `patient.read` / `offline_copy.read` entries in `access.activity`.

## 6. Verification Plan & P03 Definition of Done (`JDC-REV-009` §9 & `JDC-REV-010`)
- **Unit & domain tests:** Patient validation/duplicate rules, exact-decimal NPR catalogue rules, appointment state transitions, canonical payload hashing (including `expected_row_version` & `actor_account_id` scope), signed receipt verification, role-partitioned offline payload filtering, authorization-before-replay checks.
- **PostgreSQL 18 Testcontainers concurrency & atomicity tests:** Concurrent same-chair booking (`23P01` single-winner), optimistic concurrency (`row_version`) conflict detection, single-transaction rollback proving business + sync log + audit roll back together via `IClinicTransactionScope`, idempotent replay + tampered canonical-hash rejection, blocked-device denial, patient read & `/api/v1/offline-copy` audit persistence.
- **Browser lifecycle, lost-response & failure-recovery tests (`JDC-REV-010`):** Automated Playwright/Chromium tests verifying 7-day retention pruning without dropping unsynced outbox items, encrypted IndexedDB outbox persistence across browser reload, lost-HTTP-response retry idempotency (server committed, client dropped connection, retry receives authentic signed receipt), local idle lock & multi-tab Web Locks coordination, account switching without key leakage, simulated storage-eviction/power-loss recovery UX (honestly documenting browser limits without claiming OS durability guarantees), and visible conflict UI on concurrent chair booking.
- **Quality gates (`SS-STD-001 v1.0`):** `dotnet format`, `dotnet build` 0 warnings (Roslyn 10-line analyzer `SS001`/`SS002`/`SS003`), MSBuild + assembly architecture tests, `>= 80%` business/application line coverage enforced in CI for `Patients`, `Catalogue`, `Appointments`, and `Access`, 0 high/critical vulnerabilities, Gitleaks clean, Docker + Compose verification green.
- **Retained operational obligations:** `V16`, `V18`, `OP-02`, `OFF-02`, `OFF-05` remain explicitly tracked until closed with field evidence.
