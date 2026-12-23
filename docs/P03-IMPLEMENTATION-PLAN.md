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

## 5. Role-Partitioned Encrypted Offline Workflows & Sync Protocol (`JDC-REV-009` §1–§7)
1. **Seven-day encrypted offline retention & local locking (`ADR-05`, `N9`):**
   - Clinic PWA stores at most a **7-day rolling window** of encrypted local schedule/patient-contact records in IndexedDB (expired records purged automatically on startup/sync).
   - 10-minute idle screen lock clears decrypted in-memory keys and requires local PIN/re-unlock (or online re-auth).
2. **Role-separated keys, key wrapping & controlled recovery (`ADR-06`, `ADR-09`):**
   - Separate IndexedDB key partitions per role domain (`reception_schedule_key` vs future `clinical_key` in P04); receptionist accounts NEVER receive or wrap clinical keys.
   - Local data-encryption keys (DEKs) are wrapped with a per-user/per-device key-encryption key (KEK) derived via WebCrypto PBKDF2/HKDF; controlled recovery requires authenticated server-side verification on a non-blocked registered device and is audited in `access.activity`.
3. **Encrypted durable outbox & synchronization receipts:**
   - Offline writes are persisted in an encrypted IndexedDB outbox with immutable `operation_id` (UUID), `expected_row_version`, and retry metadata.
   - Server issues signed/encrypted synchronization receipts (`sync_receipt_id`, `operation_id`, `outcome`, `server_row_version`, `occurred_utc`) persisted locally so retry/crash recovery is deterministic and user-visible.
4. **Account switching, device revocation & explicit offline limitations:**
   - Switching accounts on a shared clinic workstation immediately wipes prior in-memory keys, revokes prior server session (`JDC-SEC-003`), and isolates outbox items by `author_account_id` (carrying both `actor_account_id` and `transmitting_account_id` in audit).
   - Blocked devices (`access.registered_device.is_blocked = true`) are immediately denied `/api/v1/offline-copy`, `/api/v1/sync/operations`, and recovery-key release (`403 Forbidden`).
   - Explicit offline limitations preserved: browser storage eviction (`OFF-02`) and OS-reboot durability (`OFF-05`) remain explicitly tracked; offline writes cannot bypass server-side `btree_gist` chair collision rules.
5. **Canonical server-computed payload hashing:**
   - Client does **not** self-certify payload hashes; the server computes canonical SHA-256 over the normalized command DTO (`operation_type`, `resource_id`, normalized fields) and compares against `appointments.sync_operation_log.canonical_payload_hash`.
   - Same `operation_id` + mismatched canonical hash → rejected (`409 Conflict`, `payload_hash_mismatch`) and audited.
6. **Atomic business operation, synchronization record & audit persistence:**
   - Every offline sync operation executes the business mutation (`patients.*` / `appointments.*`), inserts the `sync_operation_log` record, and appends the `access.activity` audit entry inside **one single PostgreSQL transaction** (zero partial writes or un-audited mutations on rollback).
7. **Authorization checks BEFORE idempotent replay responses:**
   - Every `/api/v1/sync/operations` request validates live session, device status, and current server-side permissions **before** consulting `sync_operation_log` for idempotent replay, ensuring a revoked or downgraded user can never retrieve prior sync receipts via replay.

## 6. Verification Plan & P03 Definition of Done (`JDC-REV-009` §9)
- **Unit & domain tests:** Patient validation/duplicate rules, exact-decimal NPR catalogue rules, appointment state transitions, canonical payload hashing, role-partitioned offline payload filtering, authorization-before-replay checks.
- **PostgreSQL 18 Testcontainers concurrency & atomicity tests:** Concurrent same-chair booking (`23P01` single-winner), optimistic concurrency (`row_version`) conflict detection, single-transaction rollback proving business + sync log + audit roll back together, idempotent replay + tampered canonical-hash rejection, blocked-device denial, patient read & write audit persistence.
- **Browser lifecycle & concurrency regression tests (`JDC-REV-009` §9):** Automated Playwright/Chromium tests verifying 7-day retention pruning, encrypted IndexedDB outbox persistence across browser reload, local idle lock clearing keys, account switching between roles without key leakage, offline-to-online sync receipt reconciliation, and visible conflict UI on concurrent chair booking.
- **Quality gates (`SS-STD-001 v1.0`):** `dotnet format`, `dotnet build` 0 warnings (Roslyn 10-line analyzer `SS001`/`SS002`/`SS003`), MSBuild + assembly architecture tests, `>= 80%` business/application line coverage enforced in CI for `Patients`, `Catalogue`, `Appointments`, and `Access`, 0 high/critical vulnerabilities, Gitleaks clean, Docker + Compose verification green.
- **Retained operational obligations:** `V16`, `V18`, `OP-02`, `OFF-02`, `OFF-05` remain explicitly tracked until closed with field evidence.
