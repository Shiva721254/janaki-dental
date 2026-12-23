# P03 — Implementation Plan (Patients, Treatment Catalogue, Appointments & Role-Partitioned Offline Workflows)

- **Status:** Planning only — submitted for separate architect & owner approval (**do not start P03 implementation until PR #3 is merged and P03 is formally approved**).
- **Baseline:** `JDC-ARCH-001` rev 1.0 (`ADR-01`–`ADR-12`), `SS-STD-001 v1.0` (`5fcd88a646e4b869c2d71b426580175b7aa2eee9`), P01 foundation, P02 Identity/Access/Audit.
- **Scope Guardrail:** Planning document only. Zero P03 application code, zero real patient data, zero deployment.

---

## 1. Patients Module (`Janaki.Modules.Patients` — `patients` schema)
- **Aggregate & schema:** `patients.patient` (`patient_id` UUID PK, `clinic_number` unique human-readable ID, `full_name`, `phone`, `date_of_birth`, `notes_non_clinical`, `is_active`, `row_version` BIGINT optimistic concurrency token, `created_utc`, `updated_utc`).
- **Search & duplicate detection:** Exact phone + normalized name search; server-side duplicate warning before creation; zero clinical diagnosis data stored in `patients` schema (strictly partitioned from `clinical` schema).
- **Authorization & audit:** Requires `appointments.read` / `appointments.write` (reception/admin) or `clinical.read` (dentist/assistant per `V16`); every create/update/deactivate records `patient.*` in `IActivityAuditPort` (UUIDs only — zero patient names or phones in technical logs).
- **Cross-module contract:** Exposes read-only `IPatientSummaryPort` in `Janaki.Contracts` so `Appointments` and `Clinical` reference patients by `patient_id` without ever touching `patients.*` tables directly.

## 2. Treatment Catalogue Module (`Janaki.Modules.Catalogue` — `catalogue` schema)
- **Aggregate & schema:** `catalogue.treatment` (`treatment_id` UUID PK, `code` unique, `name`, `default_duration_minutes`, `default_fee_npr` NUMERIC(12,2) exact decimal, `is_active`, `row_version` BIGINT).
- **Price & lifecycle rules:** Exact `decimal` NPR pricing (never floating point); deactivating a treatment hides it from new bookings/invoices while preserving historical appointment and billing references.
- **Authorization & audit:** Read allowed to authenticated clinic roles; create/update/deactivate restricted to `Administrator`/`Owner` (provisional least-privilege pending `V16`) with `catalogue.*` audit events.
- **Cross-module contract:** Exposes `ITreatmentCataloguePort` in `Janaki.Contracts`.

## 3. Appointments & Chair Collision Prevention (`Janaki.Modules.Appointments` — `appointments` schema)
- **Aggregate & schema:** Extends the verified P01 `appointments.chair_reservation` foundation with `appointments.appointment` (`appointment_id` UUID PK, `patient_id` UUID, `dentist_account_id` UUID, `treatment_id` UUID NULL, `chair_number` INT > 0, `start_utc` TIMESTAMPTZ, `end_utc` TIMESTAMPTZ, `status` ENUM `scheduled|checked_in|in_progress|completed|cancelled|no_show`, `row_version` BIGINT, `idempotency_operation_id` UUID UNIQUE NULL).
- **PostgreSQL 18 `btree_gist` exclusion constraint:**
  - Enforces non-overlapping `[start_utc, end_utc)` windows per `chair_number` WHERE `status NOT IN ('cancelled', 'no_show')`.
  - Guarantees concurrent bookings across receptionists/offline sync never double-book a chair (`23P01` mapped cleanly to `409 Conflict` with visible conflict payload).
- **Time-zone discipline:** All storage in UTC (`TIMESTAMPTZ`), clinic day boundaries computed strictly via `IClinicClock` (`Asia/Kathmandu`, UTC+05:45).
- **Authorization & audit:** `appointments.read` for viewing schedule; `appointments.write` for booking/rescheduling/cancelling; `appointment.*` audit events.

## 4. Role-Partitioned Offline Workflows & Sync Protocol (`ADR-05`, `ADR-06`, `ADR-09`)
- **Role-partitioned offline cache:**
  - Receptionist offline copy contains ONLY `patients` contact summary, `catalogue` treatments, and `appointments` schedule — **zero clinical notes/charts**.
  - Dentist offline copy includes assigned clinical view only after `V16` confirmation.
  - Blocked devices (`access.registered_device.is_blocked = true`) are immediately denied `/api/v1/offline-copy` and `/api/v1/sync/operations` (`403 Forbidden`).
- **Idempotent offline write queue:**
  - Every offline mutation carries an immutable `operation_id` (UUID), `expected_row_version`, and SHA-256 `payload_hash`.
  - Server `appointments.sync_operation_log` enforces:
    - Same `operation_id` + same `payload_hash` → idempotent replay returning original encrypted sync receipt (`200 OK`).
    - Same `operation_id` + different `payload_hash` → rejected (`409 Conflict`, `payload_hash_mismatch`) and audited.
    - Chair collision (`23P01`) or `expected_row_version` mismatch → visible conflict receipt returned to client for manual resolution (never silent overwrite).
- **Mandatory headers:** Every `/api/*` endpoint continues emitting `Cache-Control: no-store, no-cache, must-revalidate` and `Pragma: no-cache`.

## 5. Verification Plan & P03 Definition of Done
- **Unit & domain tests:** Patient validation/duplicate rules, exact-decimal NPR catalogue rules, appointment state transitions, offline payload-hash mismatch & idempotency logic, role-partitioned offline payload filtering.
- **PostgreSQL 18 Testcontainers integration tests:** Concurrent same-chair booking (`23P01` single-winner), adjacent booking, cancelled-slot reuse, optimistic concurrency (`row_version`) conflict detection, idempotent `operation_id` replay + tampered `payload_hash` rejection, blocked-device sync denial, append-only audit persistence.
- **Quality gates (`SS-STD-001 v1.0`):** `dotnet format`, `dotnet build` 0 warnings (Roslyn 10-line analyzer `SS001`/`SS002`/`SS003`), MSBuild + assembly architecture tests (proving zero direct cross-module table/project access), `>= 80%` business/application line coverage enforced in CI for `Patients`, `Catalogue`, and `Appointments` (in addition to `Access`), 0 high/critical vulnerabilities, Gitleaks clean, Docker + Compose verification green.
- **Retained operational obligations:** `V16`, `V18`, `OP-02`, `OFF-02`, `OFF-05` remain explicitly tracked until closed with field evidence.
