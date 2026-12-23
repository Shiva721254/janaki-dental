# P02 — Identity, Role Permissions, MFA & Activity Audit Validation Evidence (`P02-R01`)

- **Branch:** `feature/p02-identity-access-audit` (branched from merged `develop` @ `a49b27a9ae8e533dbef685825ba13841ab38ecbd`)
- **Engineering Baseline:** `SS-STD-001 v1.0` (`Shiva721254/shiva-engineering` @ `5fcd88a646e4b869c2d71b426580175b7aa2eee9`)
- **Architecture & Approval Basis:** `ADR-01`–`ADR-12`, `docs/P02-IMPLEMENTATION-PLAN.md`, `JDC-REV-007`, `JDC-REV-008` (`P02-R01`), and explicit owner approval.
- **Scope Guardrail:** P02 Identity, Access, MFA, Shared-Device Registry & Append-Only Audit ONLY — zero P03 implementation (planning doc `docs/P03-IMPLEMENTATION-PLAN.md` only), zero P00 prototype auth reuse, zero real patient data, zero production credentials, zero deployment, zero merge to `main`.

---

## 1. `P02-R01` Security Remediation Summary (`JDC-REV-008`)

- **`JDC-P02-001` (Authorization & privilege escalation):**
  - Added explicit `RoleDelegationPolicy`: prevents self-promotion, prevents `Administrator` from creating `Owner`/`Administrator` accounts, assigning privileged roles, or resetting MFA/password or deactivating `Owner`/`Administrator` accounts; only `Owner` may manage privileged roles.
  - Enforced fresh step-up MFA on privileged operations (`CreateAccount`, `UpdateRoles`, `DeactivateAccount`, `ResetMfa`, `AdminResetPassword`, `ReactivateDevice`, `ChangePassword`).
  - Added controlled, audited one-time initial Owner bootstrap (`POST /api/v1/auth/bootstrap-owner`) requiring an explicit environment/config `JANAKI_BOOTSTRAP_TOKEN` (no hardcoded default password), permanently disabled once any account exists (`account.bootstrap_owner` audited).
- **`JDC-P02-002` (MFA & recovery hardening):**
  - Replaced in-memory TOTP replay tracking with durable, atomic PostgreSQL 18 `UPDATE access.staff_account SET last_totp_step = @step WHERE account_id = @id AND last_totp_step < @step` (survives application restarts and concurrent logins).
  - Invalid TOTP/recovery attempts increment `failed_login_count` and trigger the 5-failure lockout (`15m`).
  - Atomic single-use recovery-code consumption (`UPDATE access.recovery_code SET used_utc = @u WHERE account_id = @id AND code_hash = @h AND used_utc IS NULL` — proven single-winner under concurrent PostgreSQL 18 transactions).
  - MFA reset atomically deletes/invalidates all prior recovery codes, rotates `security_stamp`, revokes active sessions, and generates new hashed recovery codes.
  - TOTP secrets are encrypted at rest via `ISecretProtector` (`DataProtectionSecretProtector` backed by ASP.NET Core `IDataProtectionProvider` with isolated purpose `"Janaki.Access.TotpSecret.v1"`).
  - `Rfc6238TotpProvider.BuildOtpAuthUri` generates standard RFC 6238 `otpauth://totp/...&algorithm=SHA256&digits=6&period=30` URIs.
- **`JDC-P02-003` (Session & account concurrency):**
  - `access.session` stores `account_security_stamp` and inserts atomically via `INSERT ... SELECT ... FROM access.staff_account WHERE account_id = @a AND is_active = TRUE AND security_stamp = @s`.
  - `ValidateSessionAsync` checks live `account.SecurityStamp == session.AccountSecurityStamp` on every request (`security_stamp_mismatch` rejected immediately).
  - Replaced full-row login updates with targeted atomic SQL (`RecordFailedAttemptAsync`, `ResetFailedAttemptsAsync`) so concurrent logins can never overwrite `is_active`, `security_stamp`, or credentials from a stale snapshot.
- **`JDC-P02-004` (Device security):**
  - Device enrollment generates a 256-bit `DeviceCredential` stored SHA-256 hashed in `access.registered_device.credential_hash` and validated in constant time on every login (`device_untrusted` `403` for unregistered/impersonated devices).
  - Device registration is INSERT-only (`ON CONFLICT DO NOTHING` → `409 Conflict` `device_already_registered`), preventing registration from implicitly unblocking a revoked device.
  - Added explicit authorized & audited `POST /api/v1/access/devices/{deviceId}/reactivate` requiring fresh step-up MFA and rotating the device credential.
- **`JDC-P02-005` (Identity lifecycle, fail-closed config & E2E verification):**
  - **ASP.NET Core Identity reconciliation:** Uses ASP.NET Core Identity `IPasswordHasher<StaffAccountRecord>` (PBKDF2 salted hashing) + `IDataProtectionProvider` + `AuthenticationHandler` + Anti-Forgery, paired with zero-ORM `Npgsql` stores in `access.*` so `janaki_clinic_app` stays strictly bound to least-privilege PostgreSQL grants (no EF Core `IdentityDbContext` migration drift).
  - Added secure self-service `POST /api/v1/auth/change-password` and admin `POST /api/v1/access/accounts/{id}/reset-password` (both requiring step-up MFA and revoking active sessions).
  - `Janaki.Clinic.Api` **fails closed** on missing `ConnectionStrings:ClinicDb` outside `Testing` / explicit `JANAKI_ALLOW_INMEMORY_STORES=true` (proven in both unit/integration tests and Docker container smoke test).
  - **Breached-password limitation noted:** Local common/breached deny-list is enforced synchronously offline; online HIBP k-anonymity lookup is explicitly deferred until `V18` Kathmandu-to-EU connectivity confirmation so clinic password resets never break during internet outages.
  - Added complete PostgreSQL 18-backed HTTP API integration tests running in `Production` environment against real `postgres:18-alpine` under restricted `janaki_clinic_app`.

---

## 2. Reproducible Verification Commands & Actual Results

| Check | Command | Actual Result |
|---|---|---|
| Formatting verification | `dotnet format JanakiDental.sln --verify-no-changes --no-restore` | **Pass** (exit code 0) |
| Release build + hardened Roslyn 10-line analyzer | `dotnet build JanakiDental.sln --configuration Release --no-restore` | **Pass** — **0 warnings, 0 errors** across all 18 projects |
| Analyzer golden + anti-evasion + self tests | `dotnet test JanakiDental.sln --configuration Release --no-build --collect:"XPlat Code Coverage"` | **20/20 Pass** (`Janaki.Analyzer.Tests`) |
| Architecture assembly + MSBuild graph tests | *(same `dotnet test` run)* | **12/12 Pass** (`Janaki.Architecture.Tests`) |
| Unit & P02-R01 domain/application security tests | *(same `dotnet test` run)* | **13/13 Pass** (`Janaki.Unit.Tests`: delegation/escalation denial, bootstrap, TOTP replay & lockout, device impersonation & reactivation, recovery invalidation on reset, password change/reset, timeouts, failed switch) |
| HTTP security & PostgreSQL 18 concurrency/E2E tests | *(same `dotnet test` run)* | **25/25 Pass** (`Janaki.Integration.Tests`: 13 P01 + fail-closed `Production` DB test + 6 HTTPS cookie/CSRF/escalation/device tests + 6 PG18 `access` schema, `42501` immutability, TOTP replay-after-restart, concurrent recovery-code single-winner, stale security-stamp rejection, and PG18-backed HTTP API E2E tests) |
| Enforced `>= 80%` business/application coverage gate | `python deploy/check-coverage-gate.py` | **Pass** — **`Janaki.Modules.Access`: 93.23% line coverage (`372/399` lines; threshold `>= 80.0%`, fail-closed in CI)** |
| NuGet vulnerability scan (fail-closed) | `dotnet list JanakiDental.sln package --vulnerable --include-transitive` | **Pass** — **0 vulnerable packages** across all 18 projects |
| Docker fail-closed + container smoke + Compose PG18 | GitHub Actions CI (`deploy/smoke-test-containers.sh` + `deploy/verify-compose-db.sh`) | Verified green in GitHub Actions CI on revised PR #3 head |

---

## 3. P03 Planning & Retained Obligations (`JDC-REV-008`)
- **P03 Plan Authored:** `docs/P03-IMPLEMENTATION-PLAN.md` submitted for separate architectural review (planning only; zero P03 implementation started).
- **Retained Open Risks (not claimed closed):** `V16` (provisional least-privilege clinical permissions remain restrictive), `V18`, `OP-02`, `OFF-02`, `OFF-05`.
