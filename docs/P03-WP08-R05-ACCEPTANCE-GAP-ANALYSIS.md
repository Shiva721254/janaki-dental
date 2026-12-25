# JDC-P03-WP08-R05 — Independent Final Acceptance Gap Analysis & Matrix

- **Reviewed UI/Integration Baseline:** `feature/p03-wp08-live-ui-integration` @ `3b9e9d667ffe162c4302f0c219bda655527f8608` (CI `51694390724` green)
- **Unified Core Reference:** `feature/p03-patients-catalogue-appointments-offline` @ `4c6c177` (includes `2f4514c` passive core APIs and `JDC-CI-001` Node 24 policy)
- **Policy:** `SS-STD-001 v1.0`, `JDC-ARCH-001 Rev 1.0`, `P03-WP08-INTEGRATED-ACCEPTANCE.md`
- **Scope:** Independent gap analysis, cold-start offline architectural review, workflow/a11y audit, and isolated regression tests (no unified branch, CI workflow, or production changes).

---

## 1. Cold-Start Offline Authentication Assessment (`ADR-07` / `E02` / `E04`)

### Root Cause
On a cold PWA launch or browser reload while **already 100% offline** (no server response from `/api/v1/auth/me` and empty in-memory `_session`), `ClinicWorkspaceShell` renders `LockAndReauthPanel`, which currently exposes only online `POST /api/v1/auth/login`. Staff cannot invoke `unlockOfflineWorkspace` from the locked screen while offline, even when within the server-authenticated 24-hour offline unlock window.

### Architectural Verdict
- **Violation?** **Yes (PARTIAL gap against `ADR-07` and `E02`/`E04`).** `ADR-07` mandates bounded offline unlock (default 24h after server MFA, configurable 12h–7d) using the local vault passphrase when internet connectivity is absent, while preserving fail-closed expiry, 5-attempt lockout, clock-rollback detection, and non-extractable keys.

### Proposed Secure Remediation (No Auth/Encryption Weakening)
1. **No plaintext identity or role cache in `localStorage`:** Never persist roles, permissions, or session claims in unencrypted web storage.
2. **Offline Unlock Mode in `LockAndReauthPanel`:** When `!State.IsOnline`, expose an explicit *"Unlock Local Offline Vault"* form taking `AccountId` (or non-sensitive local `key_partitions` account selector) and local vault passphrase.
3. **Cryptographically Authenticated Session Restoration:**
   - Call `unlockOfflineWorkspace({ accountId, roles: [], passphrase, nowUtcMs })` (requiring a small core/adapter validation update or passing partition scope without trusting caller roles).
   - Core `unlockPartition` enforces PBKDF2 + AES-GCM DEK unwrap, persisted server `lastOnlineAuthUtcMs` (24h cap), 5-attempt lockout, 5m clock rollback, and Web Lock epoch/generation.
   - Immediately call `readCachedOfflineCopy()` to decrypt the AES-GCM-authenticated server `OfflineCopyDto` (`offline_copy:${accountId}:${deviceId}:${partition}`) and derive `ClinicSessionViewModel` (`AccountId`, `DeviceId`, `Roles`) **solely from the decrypted server-issued copy** (mapping roles fail-closed via `ApiClinicAuthUiService` rules).
   - If decryption fails, offline copy is expired (>7d), or roles are empty/unknown: clear session and remain locked.
4. **Online Reconciliation:** As soon as connectivity returns, `GetBannerStateAsync` validates `/api/v1/auth/me` and forces server reauthentication on 401/403 or revoked session.

---

## 2. Staff Workflow Audit (Functional, Security, Accessibility)

| Workflow | Verified Capabilities | Remaining Gaps |
| --- | --- | --- |
| **Patients** (`PatientManagementPanel.razor`) | Search, create, edit, duplicate confirmation, role-based write gating, offline encrypted `read_cache` search fallback, explicit `Queue Offline Update` + `HttpRequestException` fallback | Deactivate patient button not exposed in UI (service method `DeactivateAsync` exists); new patient registration requires online connectivity (by design). |
| **Appointments** (`AppointmentSchedulePanel.razor`) | Daily/Weekly toggle, create booking (Asia/Kathmandu), visible 409 chair conflict banner, Cancel button | **No Reschedule UI control** (despite `IAppointmentUiService.RescheduleAsync` existing); **no Treatment ID input** (hardcodes `TreatmentId = null`); default `_clinicDate` hardcoded to `"2027-03-10"` instead of Kathmandu today; no `HttpRequestException` offline fallback. |
| **Catalogue** (`TreatmentCataloguePanel.razor`) | List active/inactive, exact decimal NPR display, create treatment, deactivate/reactivate | **No Edit treatment UI mode** (despite `ICatalogueUiService.SaveAsync(form, editingId)` existing); no `HttpRequestException` offline fallback. |
| **Sync & Conflicts** (`PendingSyncConflictPanel.razor`) | Local vault unlock (`#vault-unlock-pass`), list decrypted pending/conflict/legacy `recovery_required` items, `Sync Pending Now` with ES256 WebCrypto verification, `Mark Reviewed` preserving `conflict` + `conflictReviewed: true`, `Refresh` cache sync | No UI display of individual operation ID / timestamp for audit cross-check; no retry-after-dropped-response live E2E yet (covered in unit regression). |
| **Accessibility (WCAG 2.2 AA)** | Skip link, `main#main-content`, `role="status"`/`role="alert"`, 44px touch targets, zero horizontal overflow at 375px and 1280px, `<label for>` bindings | Manual screen-reader pass (NVDA/VoiceOver) and automated color-contrast audit on live rendered Blazor pages remain unverified. |

---

## 3. Final P03 Integrated Acceptance Matrix (E01–E08)

| Gate | Requirement Summary | Status | Verified Evidence & Remaining Gap |
| --- | --- | --- | --- |
| **E01** | Receptionist patient create -> appointment book -> replay both op IDs -> conflicting chair booking (PG18 HTTP) | **PASS** | Backend PG18 integration test `ReceptionSyncJourneyRetainsOneBookingAndAuditsConflictAndReplay` green in CI (`51694390724`); exact replay, signed accepted/conflict receipts, UUID-only audit bindings verified. |
| **E02** | Browser login+MFA, offline bootstrap, offline op, reload, reconnect, **lost first HTTP response + retry**, visible conflict | **PARTIAL** | Live E2E (`wp08LiveApplicationE2e.mjs`) proves login+MFA, bootstrap, real network outage UI edit/queue, reload, UI vault unlock, ES256 sync, and signed conflict. **Gaps:** (1) cold-start reload *while already offline* has no locked-screen vault unlock UI; (2) dropped first HTTP 200 response + retry is verified in unit test (`R05LostFirstSyncResponseKeepsPendingUntilRetryReceiptVerified`), not yet via live browser network fault injection. |
| **E03** | Wrong op/account/device, tampered sig/payload, unknown/ambiguous/expired key, malformed/future time -> fail closed | **PASS** | Proven across 8 `offlineReceiptVerifier.test.mjs`, 7 `.NET` `receiptWireInterop.test.mjs`, 14 `browserSecurityTests.mjs`, 7/7 `wp07-contract-review`, and live E2E tampered-receipt persistence check. |
| **E04** | Server MFA timestamp retained across rotation/reprovision, exact 24h expiry, 5m rollback, 5 bad unlocks, 10m idle, 2-tab lock | **PASS** | Proven in real two-tab Chromium `browserSecurityTests.mjs` (14/14 including R04 idle expiry, lock-race, passive status, 5-failure lockout, A->B->A switch, metadata reset) and live two-tab E2E lock clearing. |
| **E05** | 5-role policy using real API, old account views cleared, blocked device, revoked session, no mock/preview leak | **PARTIAL** | Backend PG18 tests + unit tests (`R03`, `R05`) cover all 5 roles, blocked device, revoked session, and stale copy clearing. **Gap:** Live Blazor WASM E2E executes Receptionist + DentalAssistant; Dentist, Administrator, and Owner are not yet exercised end-to-end in Chromium. |
| **E06** | 7-day read-cache purge, eviction simulation, reload, outbox recovery, zero plaintext PII | **PARTIAL** | Encrypted IndexedDB inspection (zero plaintext, zero secondary DB), 7-day cache purge, partial key-loss `recovery_key_required`, and legacy envelope recovery UI are verified in Chromium. **Gap:** Production server-authorized recovery key-release provider is intentionally deferred (separate approval gate). |
| **E07** | Live PWA patient/catalogue/appointment CRUD + reschedule/cancel, mobile & keyboard-only a11y | **PARTIAL** | Live E2E verifies patient create/search/offline edit, catalogue create/deactivate/reactivate, appointment create/409 conflict/cancel, 375px/1280px layout, 44px targets, labels, and keyboard focus. **Gaps:** Catalogue edit UI, Appointment reschedule & treatment selector UI, and manual screen-reader/contrast checks remain open. |
| **E08** | All quality gates + browser/JS suite green on combined integrated SHA | **PARTIAL** | All gates are green on `feature/p03-wp08-live-ui-integration` (`51694390724`) and this R05 branch, **but** final E08 PASS requires integration onto the unified P03 branch (`feature/p03-patients-catalogue-appointments-offline`) and one combined green CI run. |

---

## 4. Prioritized Corrective Actions (Ordered by Severity)

1. **[HIGH] Implement Cold-Start Offline Vault Unlock in `LockAndReauthPanel` (F-01):** Restore offline `ClinicSessionViewModel` strictly from AES-GCM-decrypted server `OfflineCopyDto` after `unlockOfflineWorkspace` passes all WP06 policy checks.
2. **[HIGH] Add Live Browser Dropped-Response Retry Test to `wp08LiveApplicationE2e.mjs` (F-02):** Intercept/abort the first `POST /api/v1/sync/operations` response after server commit (via CDP `Fetch.enable`) and verify clicking `Sync Pending Now` replays the exact `operationId`, verifies the identical receipt, and produces zero duplicate DB mutations.
3. **[MEDIUM] Complete E07 Missing Staff UI Controls (F-03):** Add Treatment Edit mode to `TreatmentCataloguePanel.razor`, Reschedule + Treatment selector + dynamic Kathmandu today default to `AppointmentSchedulePanel.razor`, and graceful `HttpRequestException` offline handling to both panels.
4. **[MEDIUM] Expand Live E05 Five-Role Matrix in `wp08LiveApplicationE2e.mjs` (F-04):** Add live Chromium assertions for Dentist (assigned-only read, no write), Administrator (full write), and Owner (no direct patient registry access).
5. **[LOW] Manual WCAG 2.2 AA Verification (F-05):** Execute screen-reader (NVDA/VoiceOver) and contrast verification checklist on the live rendered Blazor WASM views before P03 final sign-off.

---

## 5. Retained Operational & Production Obligations (Explicitly Open)
- **V16 / V18:** External security/penetration verification and production compliance/readiness gates.
- **OP-02:** Production operational runbooks, backup/restore drills, and key-rotation drills.
- **OFF-02:** Installed-PWA storage persistence verification on target clinic hardware/OS.
- **OFF-05:** Physical OS reboot / power-loss durability verification (browser reload and simulated eviction do not satisfy OFF-05).
- **Production Recovery Key-Wrapping / Escrow Provider:** Intentionally unimplemented pending separate security/owner approval.
- **Breached-Password Screening & P00 Proof-Server Analyzer Cleanup:** Retained as tracked pre-production obligations.
