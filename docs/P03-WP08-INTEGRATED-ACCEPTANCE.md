# P03 WP08 - Integrated acceptance checklist

Execution checklist for JDC-REV-012, derived from P03 implementation plan sections 5-6 and the WP05 receipt wire profile. This is not a new architecture decision or a production approval. WP06/WP07 isolated evidence does not establish integrated acceptance.

## Integrated gates

| Gate | Scenario on the combined feature branch | Required evidence |
| --- | --- | --- |
| E01 | Authenticated Receptionist creates patient then books using a real treatment and dentist; replay both operation IDs; conflicting chair booking | PG18 HTTP regression `ReceptionSyncJourneyRetainsOneBookingAndAuditsConflictAndReplay`: valid signed accepted/conflict receipts, exact replay, one appointment, authorized offline copy, UUID-only audit bindings |
| E02 | Real browser login + MFA, server-issued offline bootstrap; create offline operation, reload, reconnect; lose first HTTP response after server commit then retry | Same operation ID and wire payload; same receipt; one database mutation; outbox remains pending until WebCrypto verification; visible conflict on competing chair booking |
| E03 | Wrong operation/account/device, altered signature or payload, unknown/ambiguous key, malformed time, future receipt, exact key expiry | Real client rejects; no sealed entry removed or marked accepted/conflict; safe error without patient fields; active identity and immutable outbox binding checked |
| E04 | Server MFA timestamp retained across hydration, password rotation and reprovision; exact 24h expiry; rollback over 5m; corrupt/missing metadata; 5 bad local unlocks; 10m idle lock | Real two-tab browser and clock-controlled cases; keys cleared across tabs; no stale read/write; outbox preserved; no local extension of server authorization |
| E05 | Role switch, role reduction, blocked device, stale/revoked session and direct API access | Five role policy cases using real API; old account views immediately cleared; no unauthorized demographics, sync replay or recovery; no mock/default preview services |
| E06 | Seven-day read-cache purge, eviction simulation, browser reload and outbox recovery | Encrypted IndexedDB inspection with synthetic data; no plaintext PII in cache/storage; expired reads removed; unsynced operations retained; explicit recovery/error UI |
| E07 | Live PWA patient search/edit, catalogue lifecycle and appointment create/reschedule/cancel; narrow/mobile screen and keyboard-only navigation | Real browser assertions, accessibility automation plus manual focus, keyboard and contrast checks; no fake success status; correct real identifiers, UTC instants and exact row-version strings |
| E08 | Complete existing quality gates plus browser/JS suite on the same combined SHA | Both existing jobs green; formatting, zero build warnings/errors, all tests, 80% module coverage floors, dependency and Gitleaks results, Docker/Compose PG18 verification. Browser/JS suite must execute in CI and fail on missing browser/test files or assertion failure; record counts, not a skipped result |

## Execution order and evidence

1. Review corrected WP06 SHA independently; require adversarial regressions before integration. Review WP07 real authenticated adapters and ensure synthetic preview remains explicitly isolated.
2. Reconcile isolated branches in the P03 integration feature branch without overwriting accepted changes. Preserve all earlier tests and quality thresholds. Do not merge to develop/main or deploy without the applicable approval.
3. Run E01-E08 on that exact integrated SHA. Record test names/counts, commit SHA, CI run IDs, coverage and unresolved failures in `PROJECT_STATE.md`. A passing isolated suite or mere test discovery is not proof of integrated execution.
4. Return one combined acceptance decision to the owner, not a series of routine approval requests. Do not mark the phase accepted while mandatory implementation gates fail or remain unexecuted.

## Retained field and production obligations

Keep V16, V18, OP-02, OFF-02 (installed-PWA persistence), OFF-05 (physical OS reboot), production key wrapping/KMS and restore drills, and breached-password screening explicitly open until their own evidence exists. Browser reload and simulated eviction do not prove physical OS durability. No real patient data, production credentials, or deployment during P03 acceptance testing.

## WP08 browser gate and interoperability fixture

Use Node.js 22+ with WebCrypto and WebSocket support and a real supported Chromium/Chrome executable. From the repository root:

```text
node --test deploy/check-offline-browser-gate.test.mjs
node deploy/check-offline-browser-gate.mjs
```

The first command validates the gate itself. The second runs the four required WP06 test files and `receiptWireInterop.test.mjs` as separate processes, includes additional `*.test.mjs` files, enforces minimum test counts per file, fails on absent files, process errors, timeouts, missing/ambiguous TAP summaries, failed/cancelled/skipped/todo tests, and requires the real two-tab browser case. It does not replace live WP07 browser/HTTP acceptance. Activate it in CI after the corrected WP06/WP07 suites are present; do not make a pre-integration branch green by allowing missing tests or skips. Add pinned syntax-aware JavaScript 10-line enforcement before final acceptance; the existing C# Roslyn analyzer does not cover JS. Handwritten browser test callbacks are included in SS-STD-001.

`tests/Janaki.Unit.Tests/Offline/receipt-wire-dotnet-fixture.json` contains three public-only synthetic envelopes generated using the actual `SyncReceiptSigner`, `SyncReceiptVerificationKey` DTO and `System.Text.Json` web serializer from accepted WP05 code (`64ce38c`). The signing key was generated ephemerally and only public JWK coordinates/signatures were retained. Cases include ordinary accepted receipt, accepted receipt with .NET JSON-escaped device identity, and conflict with null version. Key dates use the actual serialized `+00:00` representation; only signed `occurred_utc` has the prescribed six-digit Z representation. The fixture is a historical wire vector, not a current valid production key; tests use its fixed synthetic verification time. Raw WebCrypto verification of all three signatures passed independently. Never modify production JSON encoding or accepted wire dates to make a client-specific test pass.

Independent review at WP06 `21ba68692d1c32d4dd3842f597d5fd09ae9f24b7`: 13/13 existing cases including real two-tab Chromium executed successfully, while all 7 new interoperability cases failed. The gate exited 1 as required. The isolated client must handle real DTO key dates and exact .NET-signed bytes, reject exact expiry/noncanonical base64url, require stored immutable device identity, and return a failure rather than throwing on absent active binding. The persisted outbox currently omits device identity; the bootstrap still derives `lastOnlineAuthUtcMs` from local time rather than authenticated server MFA, and local idle locking must propagate globally. No integration/acceptance until independent regressions pass on a new SHA. Do not mask failures by normalizing or replacing the signed payload.

WP07 `889d55712fddb13613bd1369d3d7915b2b78d5c4` preliminary review: explicit preview isolation is improved; separately executed the CSS-only Chromium harness (1/1 pass). It is not a rendered Blazor or live API test. The patient adapter sends flat anonymous objects, whereas the real controller expects `CreatePatientRequest(PatientId, ClinicNumber, Demographics, ConfirmDuplicate)` / `UpdatePatientRequest(ExpectedRowVersion, Demographics, ConfirmDuplicate)`. Appointment creation likewise requires `CreateAppointmentRequest(AppointmentId, PatientId, Slot)` with valid dentist/treatment IDs and explicit appointment instants; current adapter sends flat fields, `Guid.Empty` dentist, null treatment and today-only date. Correct against actual contracts without changing them, and verify via real HTTP rather than status-only stubs. Implement real login/MFA and permission-gated navigation/actions, role-aware catalogue management and appointment lifecycle, and real authenticated offline-copy/outbox/receipt handling. Current status service only checks `auth/me`, uses in-memory conflict list and hardcoded offline flags; no actual offline reconciliation or reauthentication is established. Initial locked state must fail closed until identity is validated. CI and full integrated browser acceptance still pending; no acceptance/merge. Additional `*Test.mjs` files are included by the runner, but require named live WP07 browser coverage before final E07/E08.
