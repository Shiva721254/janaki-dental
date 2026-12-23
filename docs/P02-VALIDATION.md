# P02 — Identity, Role Permissions, MFA & Activity Audit Validation Evidence (`P02-R03`)

- **Branch:** `feature/p02-identity-access-audit` (branched from merged `develop` @ `a49b27a9ae8e533dbef685825ba13841ab38ecbd`)
- **Engineering Baseline:** `SS-STD-001 v1.0` (`Shiva721254/shiva-engineering` @ `5fcd88a646e4b869c2d71b426580175b7aa2eee9`)
- **Architecture & Approval Basis:** `ADR-01`–`ADR-12`, `docs/P02-IMPLEMENTATION-PLAN.md`, `JDC-REV-007`, `JDC-REV-008` (`P02-R01`), `JDC-REV-009` (`P02-R02`), `JDC-REV-010` (`P02-R03`), and explicit owner approval.
- **Scope Guardrail:** P02 Identity, Access, MFA, Shared-Device Registry & Append-Only Audit ONLY — zero P03 implementation (`docs/P03-IMPLEMENTATION-PLAN.md` clarified per `JDC-REV-010` for separate review), zero P00 prototype auth reuse, zero real patient data, zero production credentials, zero deployment, zero merge to `main`.

---

## 1. `P02-R03` Final Merge-Gate Remediation Summary (`JDC-REV-010`)

- **`006` (Bootstrap atomicity, privileges & honest HTTP test wording):**
  - Moved the `account.bootstrap_owner` audit insert **inside** the single PostgreSQL bootstrap transaction (`TryBootstrapInitialOwnerAndDeviceAsync`), eliminating post-commit audit divergence. (If a client loses its HTTP response after commit, controlled recovery uses a DB-migrator-level manual reset runbook on a fresh non-production environment or admin MFA/device recovery once an Owner is active.)
  - Strengthened `ConcurrentBootstrapAttemptsProduceExactlyOneWinnerInPostgres18` to assert exactly `1` persisted row in `access.bootstrap_state`, `access.staff_account`, `access.registered_device`, `1` `allowed` audit entry, and `1` `denied:bootstrap_already_completed` audit entry.
  - Added `ClinicRuntimeRoleIsDeniedUpdateAndDeleteOnBootstrapStateSingleton` proving PostgreSQL `42501` denial on `UPDATE`/`DELETE` of `access.bootstrap_state` under `janaki_clinic_app`.
  - *Honest test description:* `CleanDatabaseEndToEndHttpWorkflowRequiresZeroInternalServiceCalls` performs **zero internal account or device mutation calls**; it resolves `ITotpCodeProvider` strictly to compute the client-side RFC 6238 TOTP code (simulating a staff authenticator app).
- **`008` (Stamp-bound TOTP consumption, full rollback & parallel lockout):**
  - Bound `TryConsumeTotpStepAsync` to `account_id`, `is_active = TRUE`, `security_stamp = @stamp`, `(lockout_end_utc IS NULL OR lockout_end_utc <= @now)`, and `last_totp_step < @step` in both PostgreSQL 18 and in-memory stores.
  - Added `TotpConsumptionRejectsStaleSecurityStampAfterConcurrentMfaResetInPostgres18` proving an old factor cannot succeed or mutate `last_totp_step` after a concurrent MFA reset.
  - Strengthened `AtomicMfaResetRollsBackCompletelyOnInvalidRecoveryCodeConstraint` to assert all 5 invariants remain intact after rollback (`SecurityStamp`, `TotpSecretProtected`, `LastTotpStep`, active `session` valid, and original `recovery_code` still consumable).
  - Added `ParallelFailedAttemptsTriggerLockoutThresholdInPostgres18` proving 5 concurrent failed attempts atomically reach `failed_login_count == 5` and set `lockout_end_utc`.
- **`009` (Stale device credential version, revocation timestamp & in-memory atomicity):**
  - Added `StaleDeviceCredentialVersionWithNullRevocationIsRejectedAndNewCredentialAcceptedInPostgres18` forcing an unrevoked (`revoked_utc IS NULL`) session with stale `device_credential_version = 1` after reactivation bumped version to `2`, proving `device_credential_rotated` rejection, old device credential denial (`device_untrusted`), and new device credential acceptance.
  - Guarded `PostgresSessionStore.RevokeByIdAsync` with `AND revoked_utc IS NULL` (proven via `RevokeByIdPreservesOriginalRevocationTimestampInPostgres18`).
  - Replaced read/replace mutations in `InMemorySessionStore` and `InMemoryDeviceStore` with synchronized `lock (_sync)` guards (touch cannot undo revocation; reactivation version increment is atomic) and enforced case-insensitive username uniqueness in `InMemoryStaffAccountStore.CreateAsync`.
- **Secret redaction & historical Graphify review thread disposition (all 10 threads resolved):**
  - Overrode `ToString()` on all 12 secret-bearing records in `src/Janaki.Contracts/AccessContracts.cs` to emit `[REDACTED]` for passwords, hashes, stamps, TOTP secrets, recovery codes, device credentials, and session tokens (proven via `SecretBearingAccessRecordsRedactSensitiveFieldsInToString`).
  - All 10 historical Graphify threads from commit `dcb0624` were triaged, fixed at the root cause, verified by regression tests, and explicitly resolved on PR #3.

---

## 2. Reproducible Verification Commands & Actual Results

| Check | Command | Actual Result |
|---|---|---|
| Formatting verification | `dotnet format JanakiDental.sln --verify-no-changes --no-restore` | **Pass** (exit code 0) |
| Release build + hardened Roslyn 10-line analyzer | `dotnet build JanakiDental.sln --configuration Release --no-restore` | **Pass** — **0 warnings, 0 errors** across all 18 projects |
| Analyzer golden + anti-evasion + self tests | `dotnet test JanakiDental.sln --configuration Release --no-build --collect:"XPlat Code Coverage"` | **20/20 Pass** (`Janaki.Analyzer.Tests`) |
| Architecture assembly + MSBuild graph tests | *(same `dotnet test` run)* | **12/12 Pass** (`Janaki.Architecture.Tests`) |
| Unit & P02-R03 domain/application security tests | *(same `dotnet test` run)* | **19/19 Pass** (`Janaki.Unit.Tests`: includes `ToString()` secret redaction + duplicate-username & atomic revocation tests alongside all 17 prior tests) |
| HTTP security & PostgreSQL 18 concurrency/rollback/E2E tests | *(same `dotnet test` run)* | **33/33 Pass** (`Janaki.Integration.Tests`: 13 P01 + fail-closed `Production` DB + 7 deterministic HTTPS cookie/CSRF/Receptionist-403/escalation/device tests + 13 PG18 `access` schema, `42501` immutability on `activity` & `bootstrap_state`, concurrent bootstrap exact-1-set, TOTP stale-stamp race, full 5-invariant MFA reset rollback, parallel 5-failure lockout, unrevoked stale `device_credential_version` + new-credential login, `RevokeById` timestamp preservation, key-ring restart, concurrent recovery single-winner, and clean-DB HTTP E2E tests) |
| Enforced `>= 80%` business/application coverage gate | `python deploy/check-coverage-gate.py` | **Pass** — **`Janaki.Modules.Access`: 96.39% line coverage (`400/415` lines; threshold `>= 80.0%`, fail-closed in CI)** |
| NuGet vulnerability scan (fail-closed) | `dotnet list JanakiDental.sln package --vulnerable --include-transitive` | **Pass** — **0 vulnerable packages** across all 18 projects |
| Docker fail-closed + container smoke + Compose PG18 + container replacement | GitHub Actions CI (`deploy/smoke-test-containers.sh` + `deploy/verify-compose-db.sh`) | Verified green in GitHub Actions CI on final PR #3 head |

---

## 3. Accepted Deviations, P03 Plan & Retained Obligations
- **Accepted architectural deviation (`JDC-REV-009`):** Custom PostgreSQL 18 `Npgsql` identity lifecycle using ASP.NET Core Identity cryptographic primitives (`IPasswordHasher<T>`, `IDataProtectionProvider`, `AuthenticationHandler`, Anti-Forgery).
- **Pre-production obligations retained:** Production Data Protection key wrapping/KMS & backup-restore drill, comprehensive breached-password screening before P07 production readiness, and retained field risks `V16`, `V18`, `OP-02`, `OFF-02`, `OFF-05`.
- **P03 Plan Clarified (`JDC-REV-010`):** `docs/P03-IMPLEMENTATION-PLAN.md` updated with canonical encoding (`expected_row_version` + `actor_account_id` scope), signed receipt authenticity & author/device/permission replay binding, bounded offline unlock + unsynced-outbox retention handling + KEK parameters + Web Locks multi-tab coordination, lost-response & power/eviction tests, `IClinicTransactionScope` contract coordination, and `/api/v1/offline-copy` read auditing (planning only; zero P03 implementation started).
