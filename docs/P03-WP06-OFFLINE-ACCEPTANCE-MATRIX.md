# P03 WP06 — Encrypted Offline Workflows Acceptance-Test Matrix

- **Status:** Prepared under `JDC-REV-012` and updated under `JDC-REV-013` to distinguish **planned WP06 verification** from **executed server-side prerequisite evidence** (zero shared sync, encryption, or offline client infrastructure implemented in WP03).
- **Traceability Baseline:** `JDC-ARCH-001` (`ADR-05`, `ADR-06`, `ADR-09`, `N9`), `docs/P03-IMPLEMENTATION-PLAN.md` (`JDC-REV-009`, `JDC-REV-010`, `JDC-REV-011`), `SS-STD-001 v1.0`.
- **Data Rule:** Synthetic data only. Zero real patient information, zero clinical/billing P04 scope (`clinical.*` and `billing.*` deferred to P04).

---

## 0. Verification Status Summary (Planned vs Executed Evidence)

| Scope | Status | Executed Evidence |
|---|---|---|
| **WP06 Client Policy, WebCrypto & Adversarial Two-Tab Headless Chrome Tests** | **Executed (C# Unit + Node WebCrypto + Real Headless Chrome Two-Tab)** | `OfflinePolicyUnitTests.cs` (15 C# tests: span-scoped vault with zero raw-key escape, single `janaki-offline-mutex`, strict epoch/account/storage fail-closed, pre-operation idle/expiry/rollback guard, negative failure-count rejection, role-partition guard); `offlineLockCoordinator.test.mjs` (4 tests); `offlineCryptoAndStore.test.mjs` (3 WebCrypto PBKDF2-310k / non-extractable DEK / `rewrapDataKey` rotation / AAD tamper tests); `browserSecurityTests.mjs` (real two-tab headless Chrome adversarial suite exercising live `CryptoKey` sessions, cross-tab lock/account-switch clearing real DEK without reload, epoch regression/corruption fail-closed, `expectedRowVersion` AAD tamper rejection, duplicate `operationId` rejection, expired-outbox write blocking, `unsynced_outbox_exists_rekey_required` reprovisioning guard, outbox-preserving passphrase rotation, IDB `tx.oncomplete` durability, and corrupt failure-counter rejection). |
| **WP06 Integrated Blazor UI & WP05 Sync / `ES256` Receipt Cases (`WP06-AT-03`, `04`, `17`–`19`)** | **Planned — NOT YET EXECUTED** | End-to-end Blazor PWA UI + WP05 `/api/v1/offline-copy`, `/api/v1/sync/operations`, `ES256` receipt signing/rotation, and server recovery-key release remain planned pending WP05/WP07 integration. |
| **Prerequisite Server Controls (P02 + WP01 + WP03)** | **Executed (Prerequisite Only)** | P02 Access/MFA/Device revocation + `Cache-Control: no-store`; WP01 `IClinicTransactionScope` + repeatable P03 schemas; WP03 Catalogue PG18 concurrency, atomic rollback, and deny-by-default auth. These do **not** satisfy full browser/sync `WP06-AT-01`..`WP06-AT-20`. |
| **Manual Device / Field Obligations (`V16`, `V18`, `OP-02`, `OFF-02`, `OFF-05`, Production KMS)** | **Open — NOT YET EXECUTED** | Tracked in `PROJECT_STATE.md`; cannot be closed by automated unit or browser tests alone. |

---

## 1. Test Layers & Dependencies

| Layer | Runner / Harness | Integration Dependencies |
|---|---|---|
| **L1 — Client Crypto & Policy Unit Tests** | JS/TS WebCrypto + Vitest/Playwright harness or .NET domain unit tests | WP06 client crypto/outbox modules (no DB required) |
| **L2 — Server Sync & Keyset Integration Tests** | xUnit + PostgreSQL 18 Testcontainers + `WebApplicationFactory` | WP01 (`IClinicTransactionScope`), WP02 (`Patients`), WP03 (`Catalogue`), WP04 (`Appointments`), WP05 (`sync_operation_log`, `ES256` receipt signing) |
| **L3 — Multi-Tab Browser E2E Tests** | Playwright / Chromium (multi-tab, network offline/abort interception, IndexedDB inspection) | WP06 + WP07 Blazor WASM PWA UI |
| **L4 — Manual Host/Device Obligations** | Physical/target device checks (`OFF-02`, `OFF-05`, `V18`) | Tracked separately; never claimed as automated browser proof |

---

## 2. Acceptance-Test Matrix (All Cases Currently `Planned — Not Executed`)

### A. Role-Partitioned Encryption & Key Lifecycle (`ADR-06`, `ADR-09`)

| ID | Requirement | Preconditions | Test Action | Expected Outcome & Evidence | Layer |
|---|---|---|---|---|---|
| `WP06-AT-01` | Receptionist role-partition isolation | Authenticated receptionist on registered non-blocked device | Request `GET /api/v1/offline-copy`, inspect IndexedDB key partitions and decrypted records | Only `reception_schedule_key` partition exists; only non-clinical demographic/contact, catalogue, and schedule records present; zero `clinical_key` or clinical payload fields; `offline_copy.read` recorded in `access.activity` (UUIDs only). | L2, L3 |
| `WP06-AT-02` | KEK derivation & DEK wrapping parameters | Fresh device provisioning for synthetic staff account | Provision local offline unlock PIN/passphrase and inspect wrapped key metadata | KEK derived via WebCrypto `PBKDF2-HMAC-SHA256` with `>= 310,000` iterations and 128-bit random salt; DEK is AES-256-GCM; raw plaintext DEK and patient fields never persisted to IndexedDB or `localStorage`. | L1, L3 |
| `WP06-AT-03` | Key rotation on password change / device reactivation | Unlocked device with 1 sealed unsynced outbox entry | Trigger password change or device reactivation and complete key re-wrap | DEKs re-wrapped under new KEK; old KEK cannot unwrap; existing sealed outbox entry remains intact and decryptable/syncable after authorized re-authentication. | L1, L2 |
| `WP06-AT-04` | Controlled recovery-key release & blocked-device denial | Active registered device vs blocked device (`is_blocked = true`) | Request server-side recovery-key release from both devices | Non-blocked authenticated device receives wrapped recovery material and writes `access.activity` audit row; blocked device receives `403 Forbidden` with zero key release and denial audited. | L2 |

### B. 7-Day Rolling Retention & Unsynced Outbox Preservation (`ADR-05`, `N9`)

| ID | Requirement | Preconditions | Test Action | Expected Outcome & Evidence | Layer |
|---|---|---|---|---|---|
| `WP06-AT-05` | 7-day read-cache automatic expiry purge | IndexedDB contains read-cache entries at age `6d 23h` and `7d 01m` | Trigger startup, local unlock, and background retention tick | Entries `> 7 days` are purged automatically; entries `<= 7 days` remain readable when unlocked. | L1, L3 |
| `WP06-AT-06` | Unsynced outbox preserved past 7-day read-cache expiry | IndexedDB contains expired read-cache (`> 7d`) + 1 unsynced outbox item (`> 7d`) | Advance clock past 7 days while offline and open app | Expired read-cache purged; **unsynced outbox item is NOT discarded**; UI shows visible `"Sync Required — Offline Window Expired"` banner and blocks new offline writes until online reconciliation succeeds. | L1, L3 |
| `WP06-AT-07` | Encrypted outbox durability across browser reload | Offline mode; 1 queued appointment/patient write in encrypted IndexedDB outbox | Hard-reload browser tab and re-unlock locally | Outbox entry persists encrypted with original `operation_id` (UUID), `expected_row_version`, and retry metadata; zero plaintext PII in IndexedDB inspection. | L3 |

### C. Bounded Offline Unlock Policy (`JDC-REV-011`)

| ID | Requirement | Preconditions | Test Action | Expected Outcome & Evidence | Layer |
|---|---|---|---|---|---|
| `WP06-AT-08` | 10-minute idle screen lock | Unlocked clinic session in browser | Advance idle timer past `10 minutes` with no user interaction | In-memory `CryptoKey` references and decrypted views immediately cleared; UI transitions to lock screen requiring local unlock or online login. | L1, L3 |
| `WP06-AT-09` | 24-hour default hard offline unlock window (`[12h, 7d]` bounds pending `V18`) | Device offline with `last_online_auth_utc` older than `24h` (and 1 unsynced outbox entry) | Attempt local PIN/passphrase unlock while offline | Local offline unlock refused; UI displays `"Online Re-Authentication Required — Offline Unlock Window Expired"`; read-cache decryption and new offline writes blocked; encrypted outbox preserved intact until online login + MFA. | L1, L3 |
| `WP06-AT-10` | Server-configured unlock bound enforcement | Server policy configured to `12h` (min), `7d` (max), and invalid out-of-range (`11h`, `8d`) | Validate policy configuration and evaluate unlock at boundary | `12h` and `7d` accepted and enforced; `< 12h` or `> 7d` rejected fail-closed by configuration validation; default remains `24h` without explicit `V18` override. | L1, L2 |
| `WP06-AT-11` | Clock-rollback resistance (`> 5 minutes`) | Offline device with `last_observed_utc = T`; simulated system clock rolled back to `T - 6m` (and control test `T - 2m`) | Attempt local offline unlock | Rollback `> 5m` immediately invalidates offline unlock window and forces online re-authentication; small skew `<= 5m` does not falsely lock out legitimate users. | L1, L3 |
| `WP06-AT-12` | 5-failure local unlock lockout | Offline device with 1 sealed unsynced outbox entry | Submit 5 consecutive wrong local PIN/passphrase values, then submit the previously valid PIN | On 5th failure, local offline unlock locks and wipes local wrapped-KEK unlock credential; 6th attempt (even with old valid PIN) is rejected requiring full online login + MFA; sealed unsynced outbox remains intact for post-login reconciliation. | L1, L3 |

### D. Cross-Tab Lock Propagation & Multi-Tab Coordination (`JDC-REV-011`)

| ID | Requirement | Preconditions | Test Action | Expected Outcome & Evidence | Layer |
|---|---|---|---|---|---|
| `WP06-AT-13` | Immediate cross-tab lock propagation (manual & idle) | Tab A and Tab B open on same clinic origin, both unlocked displaying synthetic schedule | Trigger manual Lock (and separately 10m idle timeout) in Tab A | Tab A acquires `navigator.locks`, increments `session_lock_epoch` in `localStorage`, clears keys, broadcasts `LOCK_NOW` on `BroadcastChannel('janaki-clinic-lock')`; **Tab B immediately drops in-memory keys/decrypted views and switches to lock screen without reload**. | L3 |
| `WP06-AT-14` | Cross-tab account switch & outbox isolation | Tab A and Tab B unlocked as Staff User 1 with 1 unsynced outbox item | Switch account to Staff User 2 in Tab A | Prior server session revoked (`JDC-SEC-003`), Tab B immediately locked/reset, User 1 keys wiped, User 1 outbox isolated by `author_account_id`; if transmitted later, audit records both `actor_account_id` and `transmitting_account_id`. | L2, L3 |
| `WP06-AT-15` | Multi-tab outbox & sync flush serialization (`navigator.locks`) | Tab A and Tab B both trigger concurrent outbox writes and sync flush | Execute overlapping writes + reconnect sync from both tabs | `navigator.locks` serializes critical sections; zero outbox sequence corruption and zero duplicate uncoordinated transmissions. | L3 |
| `WP06-AT-16` | Fail-closed fallback when `BroadcastChannel` or `navigator.locks` unavailable | Simulated browser environment with `BroadcastChannel` disabled | Trigger lock in Tab A, then attempt read/decrypt or focus Tab B | `window.storage` event + pre-operation `session_lock_epoch` check forces Tab B to lock immediately; no sensitive keys or patient data ever stored in `localStorage`. | L1, L3 |

### E. Asymmetric `ES256` Receipt Verification, Idempotency & Failure Recovery (`JDC-REV-010`, `JDC-REV-011`)

| ID | Requirement | Preconditions | Test Action | Expected Outcome & Evidence | Layer |
|---|---|---|---|---|---|
| `WP06-AT-17` | Lost-HTTP-response retry idempotency & `ES256` verification | Queued outbox write; network proxy drops HTTP response *after* server commits `sync_operation_log` | Client retries same `operation_id` + canonical payload upon reconnect | Server validates live session/device/permissions **before** replay lookup, returns identical `ES256`-signed receipt; client verifies signature via WebCrypto `SubtleCrypto.verify` + `operation_id`/`actor_account_id`/`device_id` binding and transitions outbox item to `Accepted` with no duplicate business record. | L2, L3 |
| `WP06-AT-18` | Fail-closed rejection of forged, tampered, or cross-user receipts | Client receives receipt with (a) modified `outcome`/`server_row_version`, (b) unknown/expired `key_id`, or (c) mismatched `actor_account_id`/`device_id`/`operation_id` | Process receipt in client sync coordinator | Client rejects receipt fail-closed, surfaces explicit sync integrity error banner, **does NOT mark outbox item `Accepted` or delete it**, and records diagnostic event with UUIDs only. | L1, L3 |
| `WP06-AT-19` | `ES256` key rotation (`key_id` rollover) | Server rotates active `ES256` signing key from `key-1` to `key-2` while retaining `key-1` public JWK in `/api/v1/sync/receipt-keys` | Verify historical `key-1` receipt and new `key-2` receipt on client | Both historical (`key-1`) and new (`key-2`) receipts verify cleanly; private signing key never exposed in any API response or client bundle. | L1, L2 |
| `WP06-AT-20` | Blocked device denial, concurrent conflict UI & storage-eviction/power-loss recovery UX | (a) Device blocked server-side; (b) Two clients book overlapping chair (`23P01`); (c) Simulated IndexedDB eviction (`OFF-02`) or truncated write | Execute reconnect sync and inspect UI & server audit | (a) `403 Forbidden` on `/api/v1/offline-copy` and `/api/v1/sync/operations`; (b) `409 Conflict` surfaces visible conflict resolution UI without silent overwrite; (c) Evicted/corrupt local store triggers explicit recovery UX without claiming OS/browser durability guarantees (`OFF-02`/`OFF-05` remain tracked manual checks). | L2, L3 |

---

## 3. Security & Privacy Invariants Verified Across All WP06 Tests

1. **Zero plaintext sensitive data at rest in browser storage:** IndexedDB stores only AES-256-GCM ciphertext for patient/schedule/outbox payloads; `localStorage` holds only non-sensitive lock coordination metadata (`session_lock_epoch`, `lock_state`, `active_account_id` UUID).
2. **Cache-control header enforcement:** Every `/api/v1/*` endpoint (including `/api/v1/offline-copy`, `/api/v1/sync/operations`, `/api/v1/sync/receipt-keys`) emits `Cache-Control: no-store, no-cache, must-revalidate` and `Pragma: no-cache`.
3. **Authorization before idempotent replay:** Server verifies active session, non-blocked registered device, original author/device binding, and current permissions before consulting `sync_operation_log`.
4. **Canonical payload hash tampering:** Same `operation_id` with any modified canonical field (`operation_type`, `resource_id`, `expected_row_version`, `actor_account_id`, or normalized payload) returns `409 Conflict` (`payload_hash_mismatch`) and writes an audit entry.
5. **No PII in logs or diagnostics:** Automated assertions verify zero patient names, phones, secrets, or raw keys appear in server logs, `access.activity`, or browser console/diagnostics.

---

## 4. Retained Operational Obligations (Not Closed by Automated Tests Alone)

- **`V16`:** Staff role confirmation (2 clinic sources); provisional clinical permissions remain restrictive.
- **`V18`:** Real Kathmandu-to-EU connectivity, outage duration, and shared-device measurements (governs whether default `24h` offline unlock window is adjusted within `[12h, 7d]`).
- **`OFF-02` & `OFF-05`:** Interactive installed-PWA browser persistence check and physical OS reboot durability check.
- **Production Key Management:** Production Data Protection and `ES256` receipt-signing private key storage in KMS/HSM with restore drill prior to P07.
