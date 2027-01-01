# JDC-V17 - bounded synthetic workflow continuity (27 December 2026)

Owner approved six parallel workstreams, prioritizing clinic, appointment and mobile functionality, within authorized work packages. No live integrations, merges or deployments. Verified parent V16 `f066fd91e56c5904326f484c9b2c19a4483ba0d6` (475/475 tests, 67/67 browser checks, 5/5 CI jobs); accepted develop `e9f6483fefd9e0b4e95b987b4e522005c0352e54` remains unchanged. V16 review checkpoint is `c85e3553a3c04a644ac7cc5fc731fd18cb783e55`.

## Bounded implementation

- Clinic: actual selected patient summary includes only that patient's loaded Kathmandu day appointment times, chair and status. Hidden/disappearing patient selection clears details; no additional data fetch, identifiers or restricted fields shown.
- Appointments: actual reschedule draft review for a scoped active patient's existing scheduled 30-minute appointment on selected date, with valid snapshot row version and unique identity. Three fictional chairs and fixed daytime slots; exclude only the chosen original row, check other chair-blocking rows (including completed), distinguish unchanged slot, conflict and no visible conflict. The snapshot-only advisory cannot book, reschedule, reserve or guarantee availability. No server/API mutation or authorization change.
- Mobile: actual selected appointment review inline, scoped labels and visible time/chair/status; filters or snapshot replacement clear it. No storage, extra fetch or changes to shared counts.
- Administration: sums scheduled and completed chair-blocking appointment minutes separately, clipped at Kathmandu clinic-day boundaries; totals and per-chair breakdown from same loaded rows, not actual utilisation or availability. Cancelled/no-show rows excluded.
- Public website: successful synthetic receipt or identical replay shows sanitized accepted fictional selections only; changed/invalid requests cannot show stale receipt; default-disabled submission, antiforgery, existing allowlists, idempotency and separate public boundary remain. No clinic booking or contact confirmation.
- QA/governance: targeted regression tests, independent source review, full unchanged CI and V17 exact-branch isolated browser proof retaining V16 assertions. Prior Debug-only synthetic workspace still rejects Release and combined V14/V15 mode. Normal clinic startup and server endpoints unchanged.

This is not P03 WP06/WP07 acceptance, actual offline or installed PWA operation, clinical readiness, a booked/rescheduled appointment, a real clinic bridge or WCAG conformance. The browser uses the V15 disposable loopback GET fixture; accepted-server integration tests run separately with disposable PostgreSQL 18.

P00-P02 accepted; P03 conditional 5/8; WP06-WP08, WP06-AT-04/full WP06-AT-12, E06 specialist decision, P04 D01-D06/D08, P05 B01-B10, P06 WP08/R9, V16/V18 requirements (distinct from JDC-V17 iteration), OFF-02/05, OP-02, WEB-01 and real media/TLS/manual auditory accessibility, production key handling/restore and breached-password review all retained. Preserve every additional gate in PROJECT_STATE.md. No live integration, merge or deployment.

Exact-head hosted evidence must be recorded separately; this isolated source reconstruction is not an exact full checkout.
