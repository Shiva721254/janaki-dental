# JDC-V16 - bounded synthetic functional development (27 December 2026)

Owner approved six parallel workstreams, prioritizing clinic, appointment and mobile functionality, within authorized work packages. No live integrations, merges or deployments. Verified parent V15 `200c341017c0f29e2774d0747355bf645b65f081` (451/451 tests, 44/44 Chromium checks, 5/5 CI jobs); accepted develop `e9f6483fefd9e0b4e95b987b4e522005c0352e54` remains unchanged.

## Bounded implementation

- Clinic: actual scoped patient registry selection and minimal summary, cleared when the record disappears from the filtered scope; no additional fields or API calls.
- Appointments: actual reusable local 30-minute draft review across three fictional chairs, fixed daytime options and the selected Kathmandu date. It requires exactly one active scoped patient and checks chair-blocking overlaps (scheduled and completed) against the loaded data only, using half-open intervals. It is advisory, never confirms availability, creates no appointment or reservation, uses no mutation endpoint and is not server-side booking validation.
- Mobile: actual agenda chair/status selection, empty state and reset. The same day and already-scoped names are used; filters affect only the agenda, not server data or other summaries.
- Administration: daily chair counts from the loaded appointment snapshot; no financial or clinical reporting.
- Public website: standalone synthetic request accessibility and validation-feedback improvements; no new allowed values, persistence, clinic connection, booking or production submission enablement.
- QA/governance: targeted tests, full existing CI, and exact-branch isolated browser checks extending V15 while retaining all V15 assertions. No release mechanism changed. The actual draft is presented only in the prior Debug-only synthetic workspace, which still rejects Release and combined V14/V15 mode. Normal clinic startup and server endpoints unchanged.

This is not P03 WP06/WP07 acceptance, actual offline or installed PWA operation, clinical readiness, a live booked appointment, a real clinic bridge or WCAG conformance. The browser uses the V15 disposable loopback GET fixture; accepted-server integration tests run separately with disposable PostgreSQL 18.

P00-P02 accepted; P03 conditional 5/8; WP06-WP08, WP06-AT-04/full WP06-AT-12, E06 specialist decision, P04 D01-D06/D08, P05 B01-B10, P06 WP08/R9, V16/V18 **requirements** (distinct from JDC-V16 iteration), OFF-02/05, OP-02, WEB-01 and real media/TLS/manual auditory accessibility, production key handling/restore and breached-password review all retained. Preserve every additional gate in PROJECT_STATE.md. No live integration, merge or deployment.

Exact-head hosted evidence must be recorded separately; this isolated source reconstruction is not an exact full checkout.
