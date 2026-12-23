# P02 — Implementation Plan (Accounts, Role Permissions, MFA & Activity Audit)

- **Status:** Amended per `JDC-REV-006` — submitted for separate architect & owner approval (**do not start P02 implementation until PR #2 is merged and P02 is formally approved**).
- **Baseline:** `JDC-ARCH-001` rev 1.0 (`ADR-01`–`ADR-12`), `SS-STD-001 v1.0` (`5fcd88a646e4b869c2d71b426580175b7aa2eee9`), `R6` & `R15`.
- **Hard Guardrail:** **Zero reuse of P00 prototype authentication (`p00_session`, hardcoded passwords, in-memory recovery map).** Production identity uses ASP.NET Core Identity + server-backed sessions + authenticator TOTP MFA + PostgreSQL 18 `access` schema.

---

## 1. Identity & Account Lifecycle
- **Personal accounts only:** One personal account per staff member (`access.staff_account`), created by an administrator — no self-registration, no shared accounts (R6).
- **Multi-role support:** One staff member may hold multiple roles (e.g., `Owner` + `Dentist` for a small clinic).
- **Password policy:** Minimum 12 characters, ASP.NET Core Identity salted hashing, lockout on repeated failed attempts, breached-password check.
- **Offboarding / deactivation:** Closing an account immediately revokes all server-side sessions and blocks future sign-in while preserving all historical audit & clinical authorship entries (`F6.4`).
- **Support accounts:** SannaSoft holds zero standing roles in live systems; emergency support uses a time-limited account created by the owner and logged in `access.activity`.

## 2. Five-Role Provisional Permission Matrix (Least-Privilege Default Pending `V16`)
Until `V16` (2-source clinic staff confirmation) is closed, all 5 roles use **strict least-privilege provisional defaults**. Permissions are checked by explicit permission claim (never by role name), with deny-by-default on every endpoint and record-level authorization:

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

## 3. Authenticator MFA & Recovery
- **TOTP MFA (`ADR-08`):** Standard RFC 6238 authenticator app code required at sign-in.
- **Shared-device MFA rule (`JDC-REV-006`):** **No remembered/trusted MFA on shared clinic computers without explicit `V16` approval.** By default, MFA is required on every sign-in on shared workstations; any 30-day trusted-device option remains disabled unless `V16` explicitly confirms dedicated single-user clinic hardware.
- **Step-up MFA:** Sensitive actions (`access.accounts.manage` role changes, `export.full`) require fresh MFA verification.
- **Recovery:** Administrator resets lost MFA/password after in-person identity verification; single-use hashed recovery codes generated for the clinic owner; all recovery events audited in `access.activity`.

## 4. Secure Cookie Sessions, Immediate Revocation, Expiration & Account Switching
- **Opaque server-backed session identifiers (`JDC-REV-006`):** Issue cryptographically random opaque session IDs (`>= 256-bit` entropy) stored server-side in `access.session` (hashed token, `account_id`, `device_id`, `issued_utc`, `expires_utc`, `revoked_utc`). Never trust stateless/unvalidated cookie claims alone.
- **Per-request server validation:** Every authenticated request validates server-side that (a) the session exists and is neither expired nor revoked, (b) the account is still active and its security stamp matches, (c) current server-side permissions still authorize the action, and (d) the registered device is not blocked.
- **Immediate server-side revocation & stale-cookie rejection:** Logout, password reset, account deactivation, role removal, or device block immediately marks the server session revoked; any replay of a stale cookie is rejected with `401` immediately.
- **Cookie & CSRF flags:** `HttpOnly = true`, `Secure = true` (HTTPS), `SameSite = SameSiteMode.Strict`, and ASP.NET Core anti-forgery CSRF validation on all cookie-authenticated state-changing endpoints.
- **Timeouts:** 10-minute idle screen lock (`N9`), 12-hour absolute expiration requiring full re-authentication.
- **Failed account switch (`JDC-SEC-003`):** `POST /api/v1/auth/login` unconditionally revokes any existing server session and deletes the session cookie *before* validating new credentials so rejected logins can never retain prior permissions.
- **Mandatory headers:** Every `/api/*` response (including `401`/`403`/`404`/`500`) emits `Cache-Control: no-store, no-cache, must-revalidate` and `Pragma: no-cache`.

## 5. Shared-Device Registration & Revocation
- **Device registry (`access.registered_device`):** Tracks approved clinic workstation IDs, shared vs. dedicated flag, last contact timestamp, and active/blocked status.
- **Revocation:** Marking a lost/stolen workstation `blocked` immediately revokes all active server sessions tied to that device and denies `/api/v1/offline-copy`, session refresh, and recovery key release (`403`).

## 6. Append-Only Activity Auditing (`R15`)
- **Table (`access.activity`):** Stores `activity_id` (UUID), `occurred_utc`, `actor_account_id`, `transmitting_account_id`, `action`, `resource_type`, `resource_id`, `outcome`.
- **Database immutability:** `janaki_clinic_app` PostgreSQL role receives `INSERT` and `SELECT` ONLY on `access.activity` — `UPDATE` and `DELETE` are revoked at the PostgreSQL permission level (`42501`).
- **Log hygiene:** Technical logs hold record UUIDs only — zero patient names, health details, passwords, MFA secrets, or session cookies.

## 7. Authorization & Regression Test Matrix
Every endpoint in `Janaki.Clinic.Api` MUST have automated `allowed` and `refused` tests, plus explicit regression suites for:
- **Stale-cookie & immediate revocation:** Replay cookie after logout, account deactivation, role revocation, or device block → immediate `401`/`403` (+ `no-store`).
- **Account switching (`JDC-SEC-003`):** Successful switch and failed switch from an authenticated dentist both revoke the prior server session immediately (`401`).
- **MFA & recovery:** TOTP valid/invalid/replay codes, shared-device remembered-MFA disabled by default, single-use recovery code consumption + reuse rejection, admin MFA reset audit trail.
- **CSRF protection:** Cookie-authenticated `POST`/`PUT`/`DELETE` without valid anti-forgery token → rejected (`400`/`403`).
- **Session expiration:** Idle timeout and 12-hour absolute expiry reject expired sessions (`401`).
- **DB immutability:** `UPDATE`/`DELETE` on `access.activity` as `janaki_clinic_app` → PostgreSQL `42501`.

## 8. Database Migrations & Security Boundaries
- Numbered SQL migrations run exclusively under `janaki_migrator` (never `janaki_clinic_app`).
- All identity, session, role, device, and audit tables live strictly inside the `access` schema; other modules query permissions and record audit events exclusively through `Janaki.Contracts` (`IAuthorizationPort`, `IActivityAuditPort`).

## 9. Threat Model & Negative Test Cases
- **T1 (Stolen/guessed password):** Mandatory TOTP MFA (no remembered MFA on shared PCs), lockout after failed attempts, breached-password rejection.
- **T2 (Excessive rights / IDOR):** Deny-by-default policy, live server-side permission re-check per request, allowed/refused tests per endpoint.
- **T9 (Repudiation):** PostgreSQL append-only `access.activity` enforced by DB role revocation.
- **JDC-SEC-003 (Stale session on failed switch):** Server-side session revocation before credential check.
- **CSRF / Session fixation / Replay:** Opaque random session IDs, session rotation on login, `HttpOnly`/`Secure`/`SameSite=Strict`, CSRF token validation.

## 10. P02 Definition of Done, Enforced Coverage Gate & Retained P00 Risks
- All `SS-STD-001 v1.0` gates pass (`dotnet format`, `dotnet build` 0 warnings with Roslyn 10-line analyzer `SS001`/`SS002`/`SS003`, MSBuild + assembly architecture tests, unit + PostgreSQL 18 Testcontainers integration tests, 0 high/critical vulnerabilities fail-closed, Gitleaks clean, Docker + Compose smoke tests pass).
- **Enforced 80% coverage gate (`JDC-REV-006`):** CI MUST enforce **>= 80% line coverage** on `Janaki.Modules.Access` business/application logic (failing CI via automated threshold check on Cobertura output, with measured scope and documented exclusions).
- **Retained P00 operational & offline risks (explicitly tracked until closed):**
  - `V16`: 2-source clinic staff confirmation of role boundaries and shared-device MFA/lock policy.
  - `V18`: 2-source real Kathmandu-to-EU connectivity, outage duration, and clinic device inventory.
  - `OP-02`: Written EU provider verification (5 PostgreSQL 18 guarantees + 2nd immutable EU backup provider).
  - `OFF-02`: Interactive installed-PWA `navigator.storage.persist()` verification on real Chrome/Edge clinic workstation.
  - `OFF-05`: Full OS reboot durability verification (beyond browser kill).
