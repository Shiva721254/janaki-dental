# P02 — Identity, Role Permissions, MFA & Activity Audit Validation Evidence (`P02-R02`)

- **Branch:** `feature/p02-identity-access-audit` (branched from merged `develop` @ `a49b27a9ae8e533dbef685825ba13841ab38ecbd`)
- **Engineering Baseline:** `SS-STD-001 v1.0` (`Shiva721254/shiva-engineering` @ `5fcd88a646e4b869c2d71b426580175b7aa2eee9`)
- **Architecture & Approval Basis:** `ADR-01`–`ADR-12`, `docs/P02-IMPLEMENTATION-PLAN.md`, `JDC-REV-007`, `JDC-REV-008` (`P02-R01`), `JDC-REV-009` (`P02-R02`), and explicit owner approval.
- **Scope Guardrail:** P02 Identity, Access, MFA, Shared-Device Registry & Append-Only Audit ONLY — zero P03 implementation (`docs/P03-IMPLEMENTATION-PLAN.md` amended per `JDC-REV-009` for separate review), zero P00 prototype auth reuse, zero real patient data, zero production credentials, zero deployment, zero merge to `main`.

---

## 1. `P02-R02` Final Security Remediation Summary (`JDC-REV-009`)

- **`JDC-P02-006` (Complete atomic initial bootstrap):**
  - Eliminated the Owner/device circular dependency: `POST /api/v1/auth/bootstrap-owner` atomically creates the initial `Owner` account, hashed recovery codes, and initial registered workstation (`InitialDevice`) in a single PostgreSQL 18 transaction guarded by `access.bootstrap_state (singleton_id SMALLINT PRIMARY KEY CHECK (singleton_id = 1))` with `UPDATE`/`DELETE`/`TRUNCATE` revoked from `janaki_clinic_app`.
  - Proven in PostgreSQL 18: concurrent bootstrap attempts produce **exactly 1 winner** (`ConcurrentBootstrapAttemptsProduceExactlyOneWinnerInPostgres18`), and a clean-database HTTP client can bootstrap, login, and query audit logs with **zero internal service calls** (`CleanDatabaseEndToEndHttpWorkflowRequiresZeroInternalServiceCalls`).
- **`JDC-P02-007` (Protected persistent encryption keys):**
  - Configured ASP.NET Core Data Protection with stable application identity (`SetApplicationName("Janaki.Clinic.Platform")`) and durable file-system key ring (`JANAKI_DATA_PROTECTION_KEYS_DIR`, wired to named Docker volume `clinic-dpkeys:/var/lib/janaki/dpkeys` in `deploy/docker-compose.yml`).
  - **Backup, recovery & rotation policy:** Keys rotate automatically every 90 days (ASP.NET Core Data Protection default) while retaining decryption keys for existing TOTP secrets; before P07 production launch, the key-ring volume MUST be backed up with the encrypted EU database backup set (separate key-wrapping secret/KMS in production) and tested during restore drills.
  - **Docker container-replacement proof:** `deploy/verify-compose-db.sh` (Check 8 in GitHub Actions CI) bootstraps an Owner in container #1 connected to Compose PostgreSQL 18 + `clinic-dpkeys`, **destroys container #1**, starts fresh container #2 mounting the same persistent key volume, and proves HTTP `200 OK` login using the encrypted MFA secret created in container #1.
- **`JDC-P02-008` (Atomic MFA lifecycle & step-up MFA rate limiting):**
  - *Documentation correction:* In `P02-R01`, MFA reset executed `UpdateTotpSecretAsync`, `RevokeByAccountAsync`, and `ReplaceRecoveryCodesAsync` as separate DB statements rather than a single transaction. In `P02-R02`, `PostgresStaffAccountStore.ResetMfaAtomicAsync` executes TOTP secret rotation, `security_stamp` rotation, old recovery-code deletion, new recovery-code insertion, and active-session revocation inside **one single PostgreSQL transaction** (proven via `AtomicMfaResetRollsBackCompletelyOnInvalidRecoveryCodeConstraint`).
  - Applied lockout & 5-failure rate limiting to `VerifyStepUpMfaAsync` (`StepUpMfaEnforcesRateLimitLockoutAfterFiveInvalidAttempts`).
- **`JDC-P02-009` (Device lifecycle & restored regression coverage):**
  - Added `credential_version` on `access.registered_device` and `device_credential_version` on `access.session`; `ReactivateWithNewCredentialAsync` atomically increments `credential_version` and revokes device sessions, and `ValidateSessionAsync` rejects any stale session whose `device_credential_version` does not match (`device_credential_rotated`).
  - Device enrollment (`POST /api/v1/access/devices`) now requires fresh step-up MFA (`403` without valid TOTP).
  - Retained and restored all prior security assertions (multi-role union, 5-failure password lockout, deactivation/role-change revocation, Receptionist `403` on account/device/audit endpoints, `JDC-SEC-003` failed switch).

---

## 2. Reproducible Verification Commands & Actual Results

| Check | Command | Actual Result |
|---|---|---|
| Formatting verification | `dotnet format JanakiDental.sln --verify-no-changes --no-restore` | **Pass** (exit code 0) |
| Release build + hardened Roslyn 10-line analyzer | `dotnet build JanakiDental.sln --configuration Release --no-restore` | **Pass** — **0 warnings, 0 errors** across all 18 projects |
| Analyzer golden + anti-evasion + self tests | `dotnet test JanakiDental.sln --configuration Release --no-build --collect:"XPlat Code Coverage"` | **20/20 Pass** (`Janaki.Analyzer.Tests`) |
| Architecture assembly + MSBuild graph tests | *(same `dotnet test` run)* | **12/12 Pass** (`Janaki.Architecture.Tests`) |
| Unit & P02-R02 domain/application security tests | *(same `dotnet test` run)* | **17/17 Pass** (`Janaki.Unit.Tests`: 5-role matrix, multi-role union, atomic bootstrap, delegation/escalation denial, password policy, 5-failure password lockout, 5-failure step-up MFA lockout, TOTP replay & lockout, shared-PC remembered-MFA & impersonation denial, recovery invalidation on reset, deactivation/role-change revocation, idle/absolute timeouts, password change/reset, MFA-gated device enrollment & stale-session rejection after reactivation, failed switch) |
| HTTP security & PostgreSQL 18 concurrency/rollback/E2E tests | *(same `dotnet test` run)* | **28/28 Pass** (`Janaki.Integration.Tests`: 13 P01 + fail-closed `Production` DB test + 7 HTTPS cookie/CSRF/Receptionist-403/escalation/device tests + 8 PG18 `access` schema, `42501` immutability, concurrent bootstrap single-winner, TOTP replay + key-ring survival across restart, concurrent recovery single-winner, stale security-stamp rejection, atomic MFA reset rollback, and zero-internal-call clean-DB HTTP E2E tests) |
| Enforced `>= 80%` business/application coverage gate | `python deploy/check-coverage-gate.py` | **Pass** — **`Janaki.Modules.Access`: 96.39% line coverage (`400/415` lines; threshold `>= 80.0%`, fail-closed in CI)** |
| NuGet vulnerability scan (fail-closed) | `dotnet list JanakiDental.sln package --vulnerable --include-transitive` | **Pass** — **0 vulnerable packages** across all 18 projects |
| Docker fail-closed + container smoke + Compose PG18 + container replacement | GitHub Actions CI (`deploy/smoke-test-containers.sh` + `deploy/verify-compose-db.sh`) | Verified green in GitHub Actions CI on final PR #3 head (incl. container #1 → destroy → container #2 MFA login HTTP `200`) |

---

## 3. Accepted Deviations, P03 Plan & Retained Obligations (`JDC-REV-009`)
- **Accepted architectural deviation:** Custom PostgreSQL 18 `Npgsql` identity lifecycle using ASP.NET Core Identity cryptographic primitives (`IPasswordHasher<T>`, `IDataProtectionProvider`, `AuthenticationHandler`, Anti-Forgery) accepted per `JDC-REV-009`.
- **Tracked pre-production obligation:** Offline password deny-list is accepted for synthetic development only; comprehensive breached-password screening remains tracked prior to P07 production readiness.
- **P03 Plan Amended:** `docs/P03-IMPLEMENTATION-PLAN.md` updated with all 10 `JDC-REV-009` offline, sync, audit, browser-test, and P03/P04 scope-separation requirements (planning only; zero P03 implementation started).
- **Retained Open Risks (not claimed closed):** `V16`, `V18`, `OP-02`, `OFF-02`, `OFF-05`.
