# JDC-FASTTRACK-001 - authorized sprint inventory

Owner authorization: 28 December 2026; target 30 December 2026. Target maximum independently verified synthetic MVP, not production release. The active session can run implementation/verification in parallel; the deadline is a planning target, not a guaranteed completion or continuous unattended execution promise.

## Exact baseline distinction

- Accepted develop: `e9f6483fefd9e0b4e95b987b4e522005c0352e54` (read-only compare reverified identical).
- V20 isolated parent: `d1f326076088a2ca40ec4f7212c71c3b82ac450d`; 619 tests, 143 Chromium checks.
- V21/FASTTRACK candidate inherits V20; no acceptance or integration into develop is implied.
- Conditional integrated P03 evidence is on `a9b4d4eb39fa95f3c83b2c27d2ef64377011417f` (CI 51815445472). Its history diverges from develop. The offline client/outbox/recovery implementation is not present in the V21 shell; do not silently copy, merge or treat another commit's browser evidence as this candidate's evidence.

## Functional inventory

| Work package / track | Already evidenced or accepted | Authorized sprint completion / verification | Retained boundary |
|---|---|---|---|
| P03 WP01 foundation | Accepted | Regress shared contracts and schema in hosted CI | No rearchitecture |
| P03 WP02 Patients | Accepted server foundation | Scoped patient registry, explicit booking handoff, invalid synthetic identity rejection | No clinic mutation or real data |
| P03 WP03 Catalogue | Accepted server foundation | Fictional read-only catalogue: exact NPR, duration, active filtering | No actual catalogue pricing, API integration, billing or write |
| P03 WP04 Appointments | Accepted server foundation | Local conflict preview, reviewed original/proposed slot, lifecycle and linked desktop/mobile selection | No appointment writes or confirmed availability |
| P03 WP05 Sync | Accepted server foundation | Existing isolated prerequisites and regressions only | No real or live sync |
| P03 WP06 Offline | Conditional separate candidate | Existing offline-copy minimization/no-cache prerequisite regression; do not introduce offline persistence in read-only shell | E06, AT-04, full AT-12, specialist/owner implementation and acceptance gates held |
| P03 WP07 Interface | Conditional evidence | Synthetic clinic, mobile, catalogue; browser/keyboard responsive and request-budget proof | Normal clinic app activation held; no full WCAG claim |
| P03 WP08 Acceptance | Conditional separate candidate | Exact-head CI, source review, unresolved gate inventory | Formal 5/8; no automatic sign-off |
| Administration | V20 synthetic worklist | Preserve chair/time/date totals and regressions | No operational expansion |
| Public website | P06 conditional isolated slice | Existing synthetic review/receipt and default-denied submission regressions | WP08/R9, WEB-01 and real media/TLS/manual accessibility |
| P04/P05 | Held | Preparation and decision inventory only | No clinical/charting/billing implementation before separate gates |
| P07 | Held | Record blockers only | No live provider, release, migration or deployment |

## Blocking decisions and evidence

Canonical gate register: `docs/JDC-AG-PARALLEL-004-POST-INTEGRATION-READINESS.md` and `docs/P03-WP06-OFFLINE-ACCEPTANCE-MATRIX.md`. E06 requires qualified independent cryptographic specialist design review, separate owner implementation authority, actual synthetic AT-04/full AT-12 verification, then separate formal acceptance. Owner-reported scoped E07 on the integrated candidate is not general accessibility or V21 evidence. Preserve architecture V16/V18, OFF-02/05, OP-02, P04 D01-D06/D08, P05 B01-B10, P06 WP08/R9, WEB-01, manual auditory accessibility, production key handling/restore and breached-password review. No live integrations, real patient data, merges, deployments or new acceptance.

## Verification sequence

Restore; targeted Release integration build; V21/Fasttrack and inherited tests; Debug synthetic client compilation; independent source review; exact isolated hosted Actions quality and browser proof. Local actual WASM publication was blocked by Windows ComputeWasmBuildAssets task host MSB4216/MSB4027; hosted isolated workflow is required for actual runtime. Mobile filter/navigation preserves a valid explicit shared link while displaying generic status; explicit clear or parent desktop filter-away clears reviews. Assertions preserve all inherited request counts and no external/writes/storage behavior. Formal acceptance does not follow from these checks alone.
