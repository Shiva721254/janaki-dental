# P02 — Implementation Plan (Accounts, Role Permissions, MFA & Activity Audit)

- **Status:** Draft submitted for separate architect & owner approval (**do not start P02 implementation until PR #2 is merged and P02 is formally approved**).
- **Baseline:** `JDC-ARCH-001` rev 1.0 (`ADR-01`–`ADR-12`), `SS-STD-001 v1.0` (`5fcd88a646e4b869c2d71b426580175b7aa2eee9`), `R6` & `R15`.
- **Hard Guardrail:** **Zero reuse of P00 prototype authentication (`p00_session`, hardcoded passwords, in-memory recovery map).** Production identity uses ASP.NET Core Identity + authenticator TOTP MFA + PostgreSQL 18 `access` schema.

---

## 1. Identity & Account Lifecycle
- **Personal accounts only:** One personal account per staff member (`access.staff_account`), created by an administrator — no self-registration, no shared accounts (R6).
- **Multi-role support:** One staff member may hold multiple roles (e.g., `Owner` + `Dentist` for a small clinic).
- **Password policy:** Minimum 12 characters, ASP.NET Core Identity salted PBKDF2/Argon2 hashing, lockout on repeated failed attempts, breached-password check.
- **Offboarding / deactivation:** Closing an account immediately revokes active sessions and blocks future sign-in while preserving all historical audit & clinical authorship entries (`F6.4`).
- **Support accounts:** SannaSoft holds zero standing roles in live systems; emergency support uses a time-limited account created by the owner and logged in `access.activity`.

## 2. Five-Role Permission Matrix (Pending `V16` 2-Source Staff Confirmation)
Permissions are checked by **explicit permission claim**, never by role name, with deny-by-default on every endpoint and record-level checks:

| Permission | Receptionist | Dentist | Dental Assistant | Administrator | Owner |
|---|---|---|---|---|---|
| `appointments.read` | Allow | Allow | Allow | Allow | Allow |
| `appointments.write` | Allow | Deny | Deny | Allow | Deny |
| `clinical.read` | Deny *(V16)* | Allow | Allow *(V16)* | Deny | Deny *(V16)* |
| `clinical.write` | Deny | Allow | Deny *(V16)* | Deny | Deny |
| `billing.payment.write` | Allow | Deny | Deny | Deny | Deny |
| `billing.discount_or_reversal` | Deny *(V16)* | Deny | Deny | Allow | Allow |
| `access.accounts.manage` | Deny | Deny | Deny | Allow | Read-only |
| `access.activity.read` | Deny | Deny | Deny | Allow | Allow |
| `export.full` | Deny | Deny | Deny | Deny | Allow *(+MFA step-up)* |

*(All 5 open V16 clinic choices remain explicitly flagged until 2-source staff confirmation is recorded.)*

## 3. Authenticator MFA & Recovery
- **TOTP MFA (`ADR-08`):** Standard RFC 6238 authenticator app code required at sign-in; trusted known clinic computer re-prompted after 30 days.
- **Step-up MFA:** Sensitive actions (`access.accounts.manage` role changes, `export.full`) require fresh MFA verification.
- **Recovery:** Administrator resets lost MFA/password after in-person identity verification; single-use hashed recovery codes generated for the clinic owner.

## 4. Secure Cookie Sessions, Logout, Expiration & Account Switching
- **Cookie flags:** `HttpOnly = true`, `Secure = true` (HTTPS), `SameSite = SameSiteMode.Strict`, anti-forgery CSRF protection on all cookie-authenticated state-changing endpoints.
- **Timeouts:** 10-minute idle screen lock (`N9`), 12-hour absolute re-authentication window.
- **Logout & failed account switch (`JDC-SEC-003` lesson):** `POST /api/v1/auth/login` unconditionally signs out / invalidates any existing server session cookie *before* validating new credentials so a rejected login can never leave a prior account's session active.
- **Mandatory headers:** Every `/api/*` response (including 401/403/404/500) emits `Cache-Control: no-store, no-cache, must-revalidate` and `Pragma: no-cache`.

## 5. Shared-Device Registration & Revocation
- **Device registry (`access.registered_device`):** Tracks approved clinic workstation IDs, last contact timestamp, and active/blocked status.
- **Revocation:** Administrator marks a lost/stolen workstation as `blocked`; server immediately denies `/api/v1/offline-copy`, session refresh, and recovery key release (`403`) for that device ID.

## 6. Append-Only Activity Auditing (`R15`)
- **Table (`access.activity`):** Stores `activity_id` (UUID), `occurred_utc`, `actor_account_id`, `transmitting_account_id` (for offline handoff attribution), `action`, `resource_type`, `resource_id`, `outcome`.
- **Database immutability:** `janaki_clinic_app` PostgreSQL role receives `INSERT` and `SELECT` ONLY on `access.activity` — `UPDATE` and `DELETE` are revoked at the PostgreSQL permission level (`42501`).
- **Log hygiene:** Technical logs hold record UUIDs only — zero patient names, health details, passwords, or session cookies.

## 7. Authorization Test Matrix
Every endpoint in `Janaki.Clinic.Api` MUST have automated `allowed` and `refused` tests covering:
- Unauthenticated request → `401` (+ `Cache-Control: no-store`).
- Authenticated wrong role → `403` (+ `Cache-Control: no-store`).
- Deactivated account with existing cookie → `401`/`403`.
- Blocked device ID → `403`.
- Failed login while previously authenticated → prior cookie invalidated, subsequent call returns `401`.
- Attempted `UPDATE`/`DELETE` on `access.activity` as `janaki_clinic_app` → PostgreSQL `42501`.

## 8. Database Migrations & Security Boundaries
- Numbered SQL migrations run exclusively under `janaki_migrator` (never `janaki_clinic_app`).
- All identity, role, device, and audit tables live strictly inside the `access` schema; other modules query permissions and record audit events exclusively through `Janaki.Contracts` (`IAuthorizationPort`, `IActivityAuditPort`).

## 9. Threat Model & Negative Test Cases
- **T1 (Stolen/guessed password):** MFA enforcement, lockout after failed attempts, breached-password rejection.
- **T2 (Excessive rights / IDOR):** Deny-by-default policy, permission-per-endpoint tests, record-level checks.
- **T9 (Repudiation):** PostgreSQL append-only `access.activity` enforced by DB role revocation.
- **JDC-SEC-003 (Stale session on failed switch):** Regression test proving failed login invalidates prior authenticated cookie.
- **CSRF / Cookie theft:** `HttpOnly`, `SameSite=Strict`, CSRF token validation on state-changing routes.

## 10. P02 Definition of Done & Tracked Open Risks
- All `SS-STD-001 v1.0` gates pass (`dotnet format`, `dotnet build` 0 warnings with Roslyn 10-line analyzer `SS001`/`SS002`/`SS003`, architecture tests, unit + PostgreSQL 18 Testcontainers integration tests, `>= 80%` meaningful line coverage on `Janaki.Modules.Access` business/application logic, 0 high/critical vulnerabilities, Gitleaks clean, Docker smoke tests pass).
- **Explicitly tracked parallel obligations:**
  - `V16`: 2-source staff confirmation of the 5 open role-permission choices before locking final role seeds.
  - `V18`: 2-source Kathmandu-to-EU connectivity, outage duration, and clinic device inventory.
  - `OP-02`: Written EU provider verification (5 PostgreSQL 18 points + 2nd immutable EU backup provider).
  - `OFF-02`: Interactive installed-PWA `navigator.storage.persist()` verification on real Chrome/Edge clinic workstation.
  - `OFF-05`: Full OS reboot durability verification (beyond browser kill).
