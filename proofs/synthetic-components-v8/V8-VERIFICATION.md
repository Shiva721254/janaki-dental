# V8 isolated synthetic components — verification record

## Scope and provenance
- Approved V8 scope: six parallel workstreams, clinic/mobile/appointments first; no live integration, merge or deployment.
- Accepted develop checkpoint `e9f6483fefd9e0b4e95b987b4e522005c0352e54`; exact V7 parent `943710539b1e4da8839b42959aa6dbdc2344c608` (hosted run `52142122261`).
- Candidate changes are confined to `proofs/synthetic-components-v8/` and its review-branch-only GitHub-hosted CI. No production source, staging, payment or operational configuration changes.
- All patient identifiers, amounts, appointments and clinical review material are fictional; no API, durable persistence, PWA installation or actual clinical work.

## Implementation
- Clinic: assigned active fictional dentist scope, exact shared appointment summaries, read-only checked-in/completed appointment review, distinct accessible buttons. No clinical record or encounter started.
- Mobile: separate shared appointment projection, filters and simulated access/lock/reset; original fixture agenda unchanged; clear transient schedule-origin queries on dismissal/filter. Not real offline synchronization.
- Appointments: explicit waiting-list review, editor preparation, conflict-safe confirmation; only successful confirmation removes selected candidate. Shared agenda and ID continuity in memory; waiting list remains workspace-local. No durable transaction, simultaneous booking or identical remove/re-add stale-write guarantee.
- Billing: separate completed-appointment illustrative draft preparation, exact snapshot/token validation, duplicate prevention, explicit discard/confirm. Agenda reset clears prepared drafts and pending previews, navigation discards unconfirmed previews. No invoice, tax, charges or payment activation.
- Public website: unchanged exact source; add semantic and real keyboard regression to prior Chromium suite, at 1280 and 320 CSS pixels for six public routes. See PUBLIC-WEBSITE-REVIEW.md; Firefox/AT and physical/zoom checks remain pending.
- QA/DevOps: branch-only CI, integrated workflow and independent reviews. No artifact release, deploy, production changes or VPS action.

## Local verification, 2026-12-27
Strict Release build using `EnforceCodeStyleInBuild=true`, `AnalysisLevel=latest-recommended`, `Deterministic=true`: 0 warnings, 0 errors. All 593 executable assertions passed: clinic 81; mobile 138; appointments 211; clinical concept 21; billing 107; static render 10; cross-workspace 25. Pinned SS-STD-001 method-length audit: 61 syntax trees, 0 diagnostics. Node syntax verification for both browser modules; hosted interactive browser results are not asserted in this pre-run record.

Separate reviewers found no blocking clinic/mobile, waiting-list or billing findings within synthetic scope. Distinct accessible review-button names, temporary mobile query cleanup, complete billing snapshot display and navigation/reset browser checks were incorporated. Local Windows Preview restore passed but WebAssembly packaging failed at the existing `ComputeWasmBuildAssets` MSBuild task-host boundary (MSB4216/MSB4027); exact Linux hosted build/publish and Chromium verification are required. No claim of hosted PASS until exact commit/job logs are independently verified.

## Gates
P00/P01/P02 accepted; P03 conditional recognition only (5/8 formal packages); P04/P05 held; P06 standalone synthetic WP01–WP07 conditionally recognized. E06 specialist review, WP06-AT-04, full WP06-AT-12, WP07 outstanding gates, WP08/R9, V16/V18, OFF-02/05, OP-02, WEB-01 and all other outstanding gates remain mandatory. No production authorization, real data, real appointment submission, payment activation, unattended deployment, merge or deployment. This isolated proof is not formal acceptance.
