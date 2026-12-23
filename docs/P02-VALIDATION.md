# P02 — Identity, Role Permissions, MFA & Activity Audit Validation Evidence

- **Branch:** `feature/p02-identity-access-audit` (branched from merged `develop` @ `a49b27a9ae8e533dbef685825ba13841ab38ecbd`)
- **Engineering Baseline:** `SS-STD-001 v1.0` (`Shiva721254/shiva-engineering` @ `5fcd88a646e4b869c2d71b426580175b7aa2eee9`)
- **Architecture & Approval Basis:** `ADR-01`–`ADR-12` (`docs/ARCHITECTURE.md`), `docs/P02-IMPLEMENTATION-PLAN.md`, `JDC-REV-007`, and explicit owner approval.
- **Scope Guardrail:** P02 Identity, Access, MFA, Shared-Device Registry & Append-Only Audit ONLY — zero P03 clinical/patient functionality, zero P00 prototype auth reuse, zero real patient data, zero production credentials, zero deployment, zero merge to `main`.

---

## 1. Mandatory P02 Controls Implemented (`JDC-REV-007` §C)

- **Personal staff accounts & ASP.NET Core Identity hashing (`StaffAccountManagementService`):** Admin-created personal accounts only (no self-registration, no shared accounts), minimum 12-char password policy with complexity + breached-password deny-list, ASP.NET Core Identity `IPasswordHasher<StaffAccountRecord>`, lockout after 5 failed attempts (`15m`), deactivation immediately revoking all sessions while preserving audit history.
- **Five-role least-privilege provisional permission matrix (`ProvisionalPermissionMatrix`):** Explicit permission claims (`appointments.read/write`, `clinical.read/write`, `billing.payment.write`, `billing.discount_or_reversal`, `access.accounts.manage`, `access.activity.read`, `export.full`); multi-role union supported; unresolved `V16` permissions kept restrictive (`Receptionist` denied `clinical.read`, `DentalAssistant` denied `clinical.write`, `Owner` denied `clinical.read`, `Administrator` denied `export.full`).
- **Authenticator TOTP MFA & recovery (`Rfc6238TotpProvider`, `InMemoryTotpReplayGuard`):** RFC 6238 HMAC-SHA256 6-digit TOTP with replay rejection, **no remembered MFA on shared clinic computers** (`remembered_mfa_forbidden`), single-use hashed recovery codes consumed on first use, step-up MFA required for role changes, admin MFA reset rotates secret/recovery codes and revokes active sessions.
- **Opaque server-backed sessions, immediate revocation & `JDC-SEC-003` (`AccessAuthenticationService`, `JanakiSessionAuthenticationHandler`):** 256-bit cryptographically random opaque session tokens stored SHA-256 hashed in `access.session`; per-request live server-side validation of revocation, 10-minute idle timeout, 12-hour absolute timeout, active account, device block status, and live permissions; `POST /api/v1/auth/login` unconditionally revokes any prior session and clears cookie *before* credential check so failed switches can never retain prior permissions.
- **Cookie, CSRF & `no-store` protections (`AuthController`, `AccessSecurityExtensions`):** `HttpOnly = true`, `Secure = true`, `SameSite = SameSiteMode.Strict`, deny-by-default `FallbackPolicy`, ASP.NET Core anti-forgery (`[ValidateAntiForgeryToken]` + `X-CSRF-TOKEN` header) on all state-changing endpoints, and mandatory `Cache-Control: no-store, no-cache, must-revalidate` + `Pragma: no-cache` on every `/api/*` response (including `401`/`403`/`400`/`404`).
- **Shared-device registry & revocation (`DeviceRegistryService`):** Tracks clinic workstations (`access.registered_device`); blocking a device immediately revokes all server sessions tied to that device and denies subsequent logins and stale-cookie replays.
- **Append-only activity auditing (`ActivityAuditService`, `AccessSchemaMigration`, `deploy/postgres/init-clinic-db.sql`):** PostgreSQL 18 `access.activity` table with `UPDATE`, `DELETE`, and `TRUNCATE` explicitly revoked from `janaki_clinic_app` (`42501`).

---

## 2. Reproducible Verification Commands & Actual Results

| Check | Command | Actual Result |
|---|---|---|
| Formatting verification | `dotnet format JanakiDental.sln --verify-no-changes --no-restore` | **Pass** (exit code 0) |
| Release build + hardened Roslyn 10-line analyzer | `dotnet build JanakiDental.sln --configuration Release --no-restore` | **Pass** — **0 warnings, 0 errors** across all 18 projects |
| Analyzer golden + anti-evasion + self tests | `dotnet test JanakiDental.sln --configuration Release --no-build --collect:"XPlat Code Coverage"` | **20/20 Pass** (`Janaki.Analyzer.Tests`) |
| Architecture assembly + MSBuild graph tests | *(same `dotnet test` run)* | **12/12 Pass** (`Janaki.Architecture.Tests` — zero module boundary, layering, or controller violations) |
| Unit & P02 domain/application security tests | *(same `dotnet test` run)* | **15/15 Pass** (`Janaki.Unit.Tests`: 2 foundation + 13 P02 security tests covering 5-role least-privilege matrix, multi-role union, password policy, TOTP replay, shared-PC remembered-MFA denial, single-use recovery code, 5-failure lockout, 10m idle & 12h absolute expiry, deactivation/role-change revocation, step-up MFA, MFA reset, device block, failed account switch) |
| HTTP security & PostgreSQL 18 integration tests | *(same `dotnet test` run)* | **22/22 Pass** (`Janaki.Integration.Tests`: 12 P01 PG18 & API tests + 6 HTTPS cookie/CSRF/stale-cookie/role-denial/account-switch tests + 4 PG18 `access` schema migration, runtime login/audit, `42501` `UPDATE`/`DELETE` immutability, and PG18 device-block revocation tests) |
| Enforced `>= 80%` business/application coverage gate | `python deploy/check-coverage-gate.py` | **Pass** — **`Janaki.Modules.Access`: 98.13% line coverage (`315/321` lines; threshold `>= 80.0%`, fail-closed in CI)** |
| NuGet vulnerability scan (fail-closed) | `dotnet list JanakiDental.sln package --vulnerable --include-transitive` | **Pass** — **0 vulnerable packages** across all 18 projects |
| Docker builds + container smoke + Compose PG18 checks | GitHub Actions CI (`deploy/smoke-test-containers.sh` + `deploy/verify-compose-db.sh` incl. `access.activity` `DELETE` denial) | Verified green in GitHub Actions CI on PR #3 head |

---

## 3. Retained Obligations & Open Risks (`JDC-REV-007` §D)
None of the following operational/field risks are claimed closed at P02:
- `V16`: 2-source clinic staff confirmation of role boundaries and shared-device MFA/lock policy (provisional least-privilege defaults remain active).
- `V18`: 2-source real Kathmandu-to-EU connectivity, outage duration, and clinic workstation inventory.
- `OP-02`: Written EU hosting provider verification (5 PostgreSQL 18 guarantees + 2nd immutable EU backup provider).
- `OFF-02`: Interactive installed-PWA `navigator.storage.persist()` verification on real Chrome/Edge clinic workstation.
- `OFF-05`: Full OS reboot durability verification beyond browser process termination.
