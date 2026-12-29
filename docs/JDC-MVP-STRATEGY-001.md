# JDC-MVP-STRATEGY-001 — owner-approved product direction and execution crosswalk

Date: 29 December 2026. Owner approval covers product prioritization, bounded synthetic functional development and preparation. It does not provide any decision-specific specialist evidence, additional work-package authority, phase acceptance, release permission, or permission to waive any gate.

## Verified baseline

- Accepted develop remains `e9f6483fefd9e0b4e95b987b4e522005c0352e54`.
- Isolated FASTTRACK-005 candidate `3bf64f1987bac339b294f83fc03ece04347642fc`: hosted [quality CI](https://github.com/Shiva721254/janaki-dental/actions/runs/52421288839) 777/777 .NET; [actual WebAssembly CI](https://github.com/Shiva721254/janaki-dental/actions/runs/52421288873) 204/204 browser checks; 5/5 jobs, zero build warnings/errors. The candidate is not the accepted develop baseline.
- P03 formal acceptance remains 5/8; P04/P05 application implementation held; P06 standalone synthetic scope only. No baseline is merged or implicitly accepted.
- SS-STD-001 v1.0 and all 12 JDC-ARCH-001 ADRs remain authoritative.

## Product choices (strategy IDs, not clinical or accounting decision IDs)

| Strategy choice | Owner preference | Boundary |
|---|---|---|
| MVP-01 | Functional MVP first; subsequent upgrades | No change to phase acceptance criteria or safety/legal obligations |
| MVP-02 | FDI charting and structured clinical records as proposed | D01–D06 specific review, D08 and accepted P03 still mandatory |
| MVP-03 | NPR basic billing and manually recorded cash/bank/QR payments | B01–B10, accepted P03/P04; no fiscal claims or payment provider |
| MVP-04 | Online-first; advanced offline scope later | E06, P03 WP06–WP08, AT-04/full AT-12, D06/B06 and R17 still held; not a waiver or revised phase acceptance |
| MVP-05 | EU initially with provider-independent interfaces | ADR06/11, OP-02 and legal/provider review remain; no provider changes or unapproved abstractions |
| MVP-06 | Responsive installable PWA first | Existing Debug loopback synthetic scope; no normal clinic activation, device/offline field acceptance or native client authorization |
| MVP-07 | Parallel authorized development and preparation | Separate work packages/branches; no concurrent cross-module DB transaction callbacks; no merges/deployments |

## Six workstreams and next deliverables

| Track | Current scope and evidence | Next action under current authority | Held |
|---|---|---|---|
| Clinic | Synthetic registry, read-only catalogue, explicit patient-to-review handoff | Targeted correction/regression where evidenced; map P04 requirements to existing scoped contracts | Actual clinical writes, charts/history/notes/imaging; normal activation |
| Patients | Isolated valid scoped identity filtering; FASTTRACK-005 identity-label correction | Retain complete snapshot on valid read, fail safely on invalid read; no new gap substantiated | Patient mutations, real records, expanded role scope |
| Appointments | Local advisory conflicts, lifecycle and original/proposed comparison | Reject malformed response intervals before they appear as missing appointments; preserve valid cross-midnight intervals and existing GET scope | Availability guarantees, appointment writes or live integration |
| Mobile | Linked agenda and review handoff, responsive browser verification | Apply shared read-boundary correction and regress agenda; hosted WASM; local Windows environment remains limited | Native clients, persistence, offline activation, recovery, normal clinic root |
| Administration | Synthetic distinct chair/time/day totals, worklist and catalogue filter | Retain acceptance/regression evidence, prepare held billing decision mapping | Real administration, financial issue/refund/exports |
| Public | Conditional isolated P06 WP01–07; fictional request/review/receipt | Preserve disabled-by-default submission and replay/conflict evidence; prepare verified content checklist | WP08/R9, bridge, real intake, publication/WEB-01 |

No additional substantive unblocked functionality identified by the parallel review. Do not generate cosmetic changes to substitute for held implementation.

## Critical-path preparation and later sequencing (not authorization)

- [P04 Rev0.6 plan](https://github.com/Shiva721254/janaki-dental/blob/474f39bf03c69ca4330aa4f45cdb8cec62170e2a/docs/P04-PREPARATION-AND-ACCEPTANCE-PLAN.md): D01–D06 decision-specific qualified evidence, architect reconciliation and D08 after formally accepted P03 and E06 disposition. D07 remains closed. After authorization: WP01 contracts/schema/transaction, then WP02 medical history and WP03 adult/primary chart in parallel, WP04 visits, WP05 plan/WP06 corrections, WP07 private imaging per D05, WP08 offline held, WP09 authorization/audit incrementally and WP10 exact acceptance. All 80 clinical scenarios remain planned, none executed as P04 implementation. Do not reuse booking-specific lookup as clinical authority; reconcile normal scoped contracts and permission evidence.
- [P05 Rev0.1 plan](https://github.com/Shiva721254/janaki-dental/blob/cf1562ff645f5e61d9da1ce53194c704d7f67fd4/docs/P05-PREPARATION-AND-ACCEPTANCE-PLAN.md): after accepted P03/P04, B01–B09 appropriately resolved and B10 separate authority, WP01 contracts/exact money/schema, WP02 issue/numbering, WP03 manual payment record, WP04 auditable adjustment, WP05 UI, WP07 permissions incrementally. WP06 offline later only after B06/E06; WP08/09 full export/restore approvals remain. All 58 cases planned, none executed as P05 implementation. No tax rate, invoice wording or fiscal compliance inferred.
- E06: exact Rev3 `a31a20224db0229907d82c40a75679c5a16122d6`, [intake](https://github.com/Shiva721254/janaki-dental/blob/73640a0b515e0a25c68169393edbe81ac6231782/docs/P03-E06-SPECIALIST-REVIEW-INTAKE.md) qualified independent review; separate owner recovery authority; actual AT-04/full AT-12; then separate formal P03 acceptance. Online-first does not revise or waive these gates.
- P06: preserve standalone public database and explicit received-not-booked status, same-ID retry/changed-payload conflict, no clinic bridge. WEB-01 actual public content, manual auditory/device, real media/TLS and WP08/R9 remain open.
- No new reviewer qualifications verified, no specialist outreach or field evidence gathered. Existing [decision questionnaire](JDC-OWNER-AND-SPECIALIST-DECISION-QUESTIONNAIRES.md) and [handover](JDC-FASTTRACK-004-COMPLETION-HANDOVER.md) remain canonical; signed evidence must return privately, never to public repository.

## Verification and retained gates

One targeted routine correction proposed: appointment read client rejects nonpositive intervals and endpoints outside representable Kathmandu display range; full snapshot error path already exists. Four fixture regression cases: zero/negative duration in mixed valid/invalid list, unrepresentable endpoint, valid cross-midnight interval. Existing query paths, exact 16 permitted fixture GETs, no-cache, read-only/no persistence restrictions remain unchanged. Candidate-specific quality and actual WebAssembly browser CI required. Local Windows `dotnet --info` reproduced Service Control Manager access denial; no task-host or environment restrictions changed.

Preserve all outstanding gates including E06, P03 formal 5/8, WP06–WP08, AT-04/full AT-12, architecture V16/V18, OFF-02/05, OP-02, P04 D01–D06/D08, P05 B01–B10, P06 WP08/R9, WEB-01, manual auditory/device evidence, real media/TLS, production key handling/restore and breached-password review, P07 authority. No real patient/financial data, live integrations, merges or deployments.
