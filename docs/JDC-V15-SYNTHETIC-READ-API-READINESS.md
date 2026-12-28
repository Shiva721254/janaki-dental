# JDC-V15 - bounded synthetic read-only API integration (27 December 2026)

Owner approved V15 for six parallel synthetic-only workstreams and independent verification; no live integration, merge or deployment. Accepted develop remains `e9f6483fefd9e0b4e95b987b4e522005c0352e54`. The isolated parent is verified V14 candidate `1c7aed4e1845ac8888d565e7cbcb2a54ae7ab2a9` (CI `52166784305`, 436 tests; browser `52166784280`, 28 checks). This candidate does not change accepted develop.

## Six workstreams and limitations

- Clinic: actual read-only HTTP adapter retrieves the accepted patient contract by exact synthetic name; the registry shows the scoped result only. No clinical notes, real accounts, authentication or writes introduced by the browser fixture.
- Appointments: actual accepted DTOs retrieved by Kathmandu clinic date; desktop schedule and mobile agenda share one snapshot. Error clears displayed results, no cached fallback, and retry is manual. Patient names not included in the search response remain neutral.
- Mobile: actual responsive Blazor components consume the same synthetic snapshot. Browser verification covers bounded viewport and keyboard interactions; installed/offline PWA behavior remains outside this scope.
- Administration: daily status summary consumes the same retrieved appointments; no financial or real reporting behavior.
- Public website: independent TestServer checks require 404 for both clinic read routes; no actual public-to-clinic bridge.
- QA/governance: fake-handler adapter tests, real accepted controller/TestServer disposable PostgreSQL fixture tests, public boundary tests and isolated browser proof are separate layers. The browser serves fabricated DTOs over loopback only, not the actual clinic API. Existing CI is unchanged; the extra verification workflow is exact-branch only. Synthetic mode is Debug-only, rejects Release and combined V14/V15 mode, and normal client startup remains unchanged. It uses no service worker registration or production data.

No P03 WP06 or full WP07 implementation/acceptance asserted. P00-P02 accepted; P03 conditional 5/8; WP06-WP08, WP06-AT-04/full WP06-AT-12, E06 specialist decision, P04 D01-D06/D08, P05 B01-B10, P06 WP08/R9, V16/V18, OFF-02/05, OP-02, WEB-01 and real media/TLS/manual auditory accessibility, production key handling/restore and breached-password review all retained. Preserve every additional gate in PROJECT_STATE.md. No live integrations, merges or deployments.

Hosted verification results must be recorded for the exact candidate; local source reconstruction is not an exact full checkout and does not establish hosted CI or browser acceptance.
