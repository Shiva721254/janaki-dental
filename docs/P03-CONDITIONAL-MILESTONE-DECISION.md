# JDC-P03-CM-001 — Conditional P03 technical milestone decision record

Date prepared: 25 December 2026 | Project: Janaki Dental Clinic Digital Platform | JDC-ARCH-001 Rev 1.0 / JDC-REV-012 / SS-STD-001 v1.0.
Status: **Proposed conditional recognition for owner decision. Not final P03 acceptance, implementation approval, release authorization or a waiver.**

## 1. Decision and exact evidence

Owner reported JDC-AG-PARALLEL-001 read-only preparation complete on P03 baseline `a9b4d4eb` and explicitly directed that E06, WP06-AT-04 and full WP06-AT-12 remain open without waiver. Full Antigravity deliverable/commit was not supplied; completion is owner-reported, not independently certified. Owner requested this formal record and a separate P06 implementation plan for approval.

Reviewed immutable unified candidate: [a9b4d4eb39fa95f3c83b2c27d2ef64377011417f](https://github.com/Shiva721254/janaki-dental/commit/a9b4d4eb39fa95f3c83b2c27d2ef64377011417f), branch `feature/p03-patients-catalogue-appointments-offline`.
Prior verified post-integration CI [51815445472](https://github.com/Shiva721254/janaki-dental/actions/runs/51815445472), reconfirmed successful on that exact SHA. Previous log verification: 413/413 .NET tests; 47/47 offline gate (including 18 real Chromium cases as recorded in contributor evidence); 1/1 mandatory live PG18 + HTTPS + rendered WASM E2E; 9 matching migration scripts; 974 JS functions / zero violations; Access 96.41%, Patients 94.51%, Catalogue 88.61%, Appointments 97.54% line coverage. Build, Gitleaks, NuGet and Docker gates passed. No new tests executed for this decision record. Green CI does not establish a test which was not implemented, independent human cryptographic approval, clinical operational readiness or production security.

Sources: [P03 consolidated handover](P03-CONSOLIDATED-HANDOVER.md), [WP08 final acceptance evidence](P03-WP08-FINAL-ACCEPTANCE-EVIDENCE.md), [controlling WP06 acceptance matrix](P03-WP06-OFFLINE-ACCEPTANCE-MATRIX.md), [E06 decision brief](P03-E06-CONTROLLED-RECOVERY-DECISION-BRIEF.md), [Rev 3 exact decision](https://github.com/Shiva721254/janaki-dental/blob/a31a20224db0229907d82c40a75679c5a16122d6/docs/P03-E06-SYNTHETIC-RECOVERY-DR-DISPOSITION-REV3.md), [specialist intake](https://github.com/Shiva721254/janaki-dental/blob/73640a0b515e0a25c68169393edbe81ac6231782/docs/P03-E06-SPECIALIST-REVIEW-INTAKE.md).

## 2. Conditional recognition versus full formal acceptance

| Integrated gate | Disposition for exact baseline | Scope/limit |
|---|---|---|
| E01 | Verified | Tested synthetic PG18 authenticated booking/sync journey. |
| E02 | Verified | Actual offline/retry integrated live evidence; scoped environment only. |
| E03 | Verified | Receipt verification and interoperability checks. |
| E04 | Verified | Tested lock and bounded session lifecycle. |
| E05 | Verified within provisional permissions | Tested five roles, not V16 staff validation. |
| E06 | PARTIAL / OPEN | Existing encrypted retention, lockout, fail-closed and recovery-required evidence only; actual controlled recovery release and full post-lockout reconciliation unproven. |
| E07 | Scoped pass per recorded prior review | Owner's documented manual checks including supplemental NVDA and automated checks; not comprehensive accessibility certification. |
| E08 | Verified | Full CI on the exact unified candidate; not permission to merge or deploy. |

Formal WP acceptance remains WP01–WP05 only, **5/8**; WP06–WP08 remain subject to the final P03 acceptance decision. Integrated gate statuses are not interchangeable with WP acceptance. E06 and the explicit AT-04/full AT-12 acceptance items remain mandatory, not deferred out of scope, accepted by exception, reclassified, waived, or silently removed. Conditional recognition gives the owner a stable, identified synthetic technical baseline for planning; it neither closes the phase nor authorizes subsequent gated work.

## 3. Explicit residual obligations and release restrictions

- E06: genuine independent exact-Rev-3 review, qualified external human cryptographic/security decision on actual corrected design, separate owner authorization for any bounded synthetic implementation, actual real PG18/HTTPS/WASM/Chromium evidence of AT-04 and full AT-12, fresh CI and formal owner acceptance. Rev 3 author-side verification is not independent or qualified sign-off. Default provider remains unavailable.
- V16: role/shared-device confirmation from required two sources; V18: real Kathmandu-to-EU network/outage and target device/browser evidence from required two sources. Do not equate synthetic roles/latency with clinic observations.
- WEB-01/content verification where applicable; OP-02 provider capability and second immutable EU backup provider approval; OFF-02 installed-PWA persistence; OFF-05 physical reboot/power durability; production key management/recovery and restore drills, breached-password screening, P00 proof-server analyzer cleanup; other legal, operational, privacy, security and production gates are retained. The list is not a substitute for controlling records.
- Prohibited: waive acceptance items, modify clinical access/authority, activate recovery or other production providers, handle real patient data, deploy, publish real clinic content, merge any branch, begin P04/P05 implementation, or authorize P07 production. No implied authorization from the technical milestone.
- Changes to the unified candidate invalidate any blanket exact-SHA evidence claim; verify the new combined candidate and applicable regression/evidence gates before acceptance.

## 4. Independent public website sequencing

[ROADMAP.md](ROADMAP.md) explicitly allows P06 earlier after P00 approval when isolated from clinical data. P00 was accepted (JDC-REV-004), P01/P02 accepted and merged; no dependency on a final P03 decision for standalone public-site synthetic work. The proposed [P06 implementation plan](P06-PUBLIC-WEBSITE-IMPLEMENTATION-PLAN.md) is a separate owner decision. Recommend a new public-only feature branch from verified accepted `develop` at `46f559dcc6d3f6fbdf040cf426e10a3935ff70ef`, not from the unaccepted unified P03 branch or this review branch. Keep all existing isolation, privacy, content approval and integration gates. The actual restricted clinic bridge depends on separately reviewed clinical permissions/workflow, transport and integration evidence; not proposed for immediate implementation.

## 5. Formal owner decision (pending)

Recommended selection: **Recognize conditional P03 technical milestone only** at the exact candidate SHA; retain E06/AT-04/full AT-12, V16/V18 and all remaining gates as OPEN; formal P03 acceptance remains 5/8. No implementation, provider activation, deployment or any merge by this decision. Alternatively keep the prior conditional evidence status without recognizing a milestone. Full acceptance is not offered under the present evidence.

Owner decision: Pending. Decision date: Pending. Exact SHA: a9b4d4eb39fa95f3c83b2c27d2ef64377011417f. Conditions: as above. P06 standalone synthetic implementation requires separate scope approval. No owner signature or approval is inferred from preparation of this record.
