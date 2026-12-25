# JDC-P03-WP08-R06 — Independent Final Acceptance Gap Analysis & Matrix

- **Base Candidate:** `review/p03-wp08-r05-cache-identity` @ `1fab0e8a1800a602fa96b220dbea78ddbd6173de`
- **R06 Remediation Branch:** `feature/p03-wp08-r06-final-remediation`
- **Policy:** `SS-STD-001 v1.0`, `JDC-ARCH-001 Rev 1.0` (`ADR-09` role-separated encrypted offline copy), `JDC-REV-011` (bounded offline unlock), `JDC-CI-001` (Node.js 24 lifecycle policy)
- **Scope:** Focused R06 remediation (`F-01`–`F-05`) before final unified integration (no unified branch, `develop`/`main`, or production changes).

---

## 1. Cold-Start Offline Vault Unlock (`F-01` — `ADR-09` / `JDC-REV-011`)

- **Contract Mapping Fixed:** `ApiOfflineCopyDto` now preserves server-issued `roles`, `cached_utc`, `unlock_expires_utc`, `schedule_start`, and `schedule_end_exclusive`.
- **Two-Phase Cryptographic Unlock (`unlockColdStartOfflineWorkspace`):**
  1. Unwraps the per-account/partition DEK inside `unlockPartition` (enforcing PBKDF2/AES-GCM, 24h server MFA cap, 5-attempt lockout, 5m clock rollback, Web Lock epoch/generation, and `record.deviceId`) **without** exposing `state.session`.
  2. Decrypts the scoped AES-GCM `read_cache` (`offline_copy:${accountId}:${deviceId}:${partition}`) and validates `account_id`, `device_id`, non-empty recognized `roles`, `last_online_auth_utc`, and `unlock_expires_utc`.
  3. Any validation failure clears the temporary session and remains locked (`fail-closed`). Only verified server-issued identity/roles are returned as `ClinicSessionViewModel(..., IsOfflineLocalSession: true)`.
  4. Zero caller-supplied role trust, zero empty-role bypass, zero plaintext `localStorage`.
- **Online Identity-Transition Fencing:** `ClinicWorkspaceShell` fences async `RefreshBannerAsync` calls with `_refreshSeq` and calls `ClearLocalIdentityStateAsync` (locking any unlocked vault and clearing cached identity/keys) on 401/403 or any account/role change.

---

## 2. Staff Workflow & Accessibility Coverage (`F-03`, `F-04`, `F-05`)

- **Patients (`PatientManagementPanel.razor`):** Search, create, edit, duplicate confirmation, Deactivate button (online-only with graceful offline rejection), encrypted offline cache search fallback, and explicit `Queue Offline Update`.
- **Treatment Catalogue (`TreatmentCataloguePanel.razor`):** List active/inactive, exact decimal NPR display, Create, **Edit**, Deactivate/Reactivate, and graceful `HttpRequestException` offline handling (zero false success).
- **Appointments (`AppointmentSchedulePanel.razor`):** Daily/Weekly views, dynamic Kathmandu clinic date default, **Treatment ID** input, Create, **Reschedule**, Cancel, visible 409 chair conflict, and graceful `HttpRequestException` offline handling.
- **Live Five-Role Matrix (`F-04`):** `wp08LiveApplicationE2e.mjs` verifies Receptionist, Dental Assistant, Dentist, Administrator, and Owner end-to-end against real PG18 + HTTPS API + rendered Blazor WASM UI.
- **Accessibility (`F-05`):** Live Chromium E2E verifies 375px/1280px responsive layout, >= 44px touch targets, skip link, `main#main-content`, `role="status"`, `<label for>` completeness, keyboard focusability, and computed WCAG 2.2 AA contrast ratio (>= 4.5:1). **Manual screen-reader verification (NVDA/VoiceOver)** cannot be executed automatically in headless Chromium and remains explicitly documented as a manual pre-release check.

---

## 3. Updated P03 Integrated Acceptance Matrix (E01–E08)

| Gate | Requirement Summary | Status | Verified Evidence & Remaining Limitation |
| --- | --- | --- | --- |
| **E01** | Receptionist patient create → appointment book → replay both op IDs → conflicting chair booking (PG18 HTTP) | **PASS** | `ReceptionSyncJourneyRetainsOneBookingAndAuditsConflictAndReplay` green in CI. |
| **E02** | Browser login+MFA, offline bootstrap, offline op, cold-start offline unlock, reload, reconnect, **lost first HTTP response + retry**, visible conflict | **PASS** (isolated R06 branch) | Live E2E (`wp08LiveApplicationE2e.mjs`) proves outage UI edit/queue, **cold-start offline unlock via `LockAndReauthPanel` while offline**, reload, vault unlock, **CDP `Fetch.failRequest` on first HTTP 200 sync response after PG18 commit + idempotent retry (zero duplicate mutation)**, ES256 verification, and signed conflict. |
| **E03** | Wrong op/account/device, tampered sig/payload, unknown/expired key, malformed/future time → fail closed | **PASS** | 8 verifier tests + 7 `.NET` wire interop tests + 16 Chromium security tests (incl. cache-identity guards) + 7/7 contract probes + live E2E tampered-receipt check. |
| **E04** | Server MFA timestamp retained across rotation/reprovision, exact 24h expiry, 5m rollback, 5 bad unlocks, 10m idle, 2-tab lock | **PASS** | 16/16 real two-tab Chromium security tests + live two-tab E2E lock clearing. |
| **E05** | 5-role policy using real API, old account views cleared, blocked device, revoked session, no mock/preview leak | **PASS** (isolated R06 branch) | All 5 roles (Receptionist, Dentist, Dental Assistant, Administrator, Owner) verified live in Chromium + PG18 API, plus unit/PG18 blocked-device & revoked-session tests. |
| **E06** | 7-day read-cache purge, eviction simulation, reload, outbox recovery, zero plaintext PII | **PARTIAL** | Encrypted IndexedDB (zero plaintext, zero secondary DB), 7-day purge, partial key-loss `recovery_key_required`, and legacy recovery UI verified in Chromium. Production server-authorized recovery escrow provider remains intentionally deferred (separate approval gate). |
| **E07** | Live PWA patient/catalogue/appointment CRUD + reschedule/cancel, mobile, contrast & keyboard-only a11y | **PARTIAL** | Live E2E proves patient CRUD/offline edit, catalogue create/edit/deactivate, appointment create/409 conflict/reschedule, 375px/1280px layout, 44px touch targets, labels, keyboard focus, and >= 4.5:1 contrast. **Manual screen-reader (NVDA/VoiceOver) pass** remains a manual verification item. |
| **E08** | Complete quality gates + browser/JS suite green on the **unified integrated SHA** | **PARTIAL** | All gates green on `feature/p03-wp08-r06-final-remediation`; final E08 PASS requires ChatGPT's unified branch integration and combined CI run. |

---

## 4. Retained Operational & Production Obligations (Explicitly Open)

- **V16:** Clinic role confirmation with two clinic sources.
- **V18:** Real clinic Kathmandu–EU connectivity/outage and shared-device measurements.
- **OP-02:** Written provider capability verification (including PostgreSQL guarantees and second immutable EU backup provider).
- **OFF-02:** Installed-PWA storage persistence on target clinic hardware/OS.
- **OFF-05:** Physical OS reboot / power-loss durability (browser reload and simulated eviction do not satisfy OFF-05).
- **Production Recovery Key-Wrapping / Escrow Provider, Provider Approval, Restore Drills, Breached-Password Screening, and P00 Proof-Server Analyzer Cleanup:** Explicitly retained outside P03.
