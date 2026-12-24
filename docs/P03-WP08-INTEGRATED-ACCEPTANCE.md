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
