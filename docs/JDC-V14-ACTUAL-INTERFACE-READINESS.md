# JDC-V14 — bounded actual interface integration (27 December 2026)

Owner approved V14 for six parallel synthetic-only workstreams with actual clinic, appointment and mobile interface priority, independent verification, no live integrations, merge or deployment. Accepted develop remains `e9f6483fefd9e0b4e95b987b4e522005c0352e54`; verified V13 test-only candidate `361b5d20a8e6badef034bd550ce189caed4ade68` (CI `52159641505`, 426 tests, 4/4 jobs). V14 continues that isolated, unmerged candidate; it is not acceptance of V13 or a merge of either branch into develop.

## Implementation and safety boundary

- Clinic: actual `Janaki.Clinic.UI` RCL patient registry presents only scoped `PatientDetailsDto` name, clinic number and active state, native search and empty states. No clinical chart/notes, phone, date of birth or notes display.
- Appointments: actual accepted `AppointmentDto`, date overlap consistent with the accepted service, deterministic ordering, native filter, Kathmandu +05:45 modern synthetic clinic dates, scoped patient names only when supplied (else neutral). No mutation, persisted or server-side permission change.
- Mobile: actual responsive RCL agenda consumes same scoped accepted DTOs, date, labels and ordering. This is read-only display, not an installed/offline PWA client.
- Administration: actual read-only daily status count component derives from the same date and DTOs. No real financial report, billing or print functionality.
- Public website: standalone synthetic Request form submit explanation is associated programmatically with the button; availability, privacy and standalone boundary unchanged. No clinic bridge or real intake.
- QA: actual RCL server render tests plus public TestServer cases; existing full hosted CI preserved. A separate exact-branch, verification-only browser CI exercises the actual Blazor WASM client with a disposable browser and loopback static host. Synthetic fixture composition opts in only with `JdcV14SyntheticUi=true` + Debug; Release rejects opt-in. The normal App startup and existing service worker/manifest remain unchanged. The separate verification HTML omits service worker registration and uses the generated scoped stylesheet. No HTTP clinic API, authentication, browser storage, real data or provider activation. No new release mechanism.

No P03 WP06 or full WP07 implementation/acceptance is asserted. UI components are actual reusable RCL code, but the normal clinic shell is not switched over or connected to an API. The Debug-only fixture uses fabricated records matching accepted contracts, not actual services or synchronization. Visual/interactive verification covers bounded fixture behaviors, not WCAG conformance or actual clinical workflows.

P00–P02 accepted; P03 conditional 5/8; WP06–WP08, WP06-AT-04/full WP06-AT-12, E06 specialist decision, P04 D01–D06/D08, P05 B01–B10, P06 WP08/R9, V16/V18, OFF-02/05, OP-02, WEB-01 and real media/TLS/manual auditory accessibility, production key handling/restore and breached-password review all retained. Preserve every additional gate in PROJECT_STATE.md. No live integrations, merges or deployments.

Verification results must be recorded for the exact candidate after hosted CI; local source reconstruction is not a full exact checkout.
