# JDC-FASTTRACK-002 — functional development preparation

Owner authorization: 28 December 2026. **Planning and development preparation only.** P03 reconciliation planning and P04/P05 preparation run in parallel. No source reconciliation execution, application code, new migrations, live integration, real patient data, real financial transactions, provider setup, merge or deployment. This record supplements rather than supersedes canonical phase plans and decision forms. Independent workstream reviews are engineering preparation, not human clinical, accounting, cryptographic or formal acceptance.

## 1. Reverified evidence anchors

| Anchor | Exact SHA | Verified historical CI |
|---|---|---|
| Accepted develop | e9f6483fefd9e0b4e95b987b4e522005c0352e54 | 52111781676 success |
| Conditional integrated P03 | a9b4d4eb39fa95f3c83b2c27d2ef64377011417f | 51815445472 success; conditional, not accepted |
| FASTTRACK-001 Batch 2 | db7f0203e7972a61215bdc05cd5fd6219aae3587 | 52290717465 + 52290717519 success; prior evidenced 725/725 .NET and 185/185 Chromium checks, 5/5 CI jobs |
| P04 controlling preparation | 474f39bf03c69ca4330aa4f45cdb8cec62170e2a | Plan Rev 0.6; 80 planned scenarios, no P04 execution |
| P05 controlling preparation | cf1562ff645f5e61d9da1ce53194c704d7f67fd4 | 58 planned scenarios T01–T58, no P05 execution |

Remote develop and FASTTRACK-001 Batch 2 branches compared identical to the exact anchors above. The desktop checkout is stale and contains unpublished untracked materials; do not overwrite or reset it. Formal P03 acceptance is 5/8; no source or acceptance transfer from the conditional branch. These are existing results, not tests executed during this planning sprint.

## 2. P03 source reconciliation — planning only

Common ancestor: 46f559dcc6d3f6fbdf040cf426e10a3935ff70ef. In compare direction develop -> integrated P03: 96 ahead / 151 behind, divergent. From common ancestor, integrated P03 changed 199 paths and accepted develop changed 208 paths: 100 historical overlaps, 99 P03-only and 108 develop-only. Independent exact-blob comparison found 86 equal and 14 unequal in those 100 overlaps; no unresolved comparisons. Historical overlap is not synonymous with a merge conflict. Develop -> Batch 2 is 19 ahead / 0 behind, 107 paths. Direct integrated P03 <-> Batch 2 file listing was capped; do not mistake it for complete evidence.

Unequal overlap paths to classify during future authorized implementation:
- `.github/action-runtime-lock.json`, `.github/workflows/ci.yml`, `PROJECT_STATE.md`, `deploy/docker-compose.yml`, `deploy/verify-compose-db.sh`: accepted quality/CD/public deployment foundations are controlling; do not replace them with historical versions.
- `docs/P03-WP06-OFFLINE-ACCEPTANCE-MATRIX.md`: retain controlling full acceptance obligations, no reduced tests.
- `src/Janaki.Clinic.Api/Program.cs`, `src/Janaki.Clinic.Client/App.razor`, `src/Janaki.Clinic.Client/wwwroot/index.html`, `src/Janaki.Infrastructure/InfrastructureExtensions.cs`, `src/Janaki.Modules.Access/AccessModule.cs`: composition and access seams; explicit contract/DI review; preserve accepted boundaries and hold normal activation.
- `tests/Janaki.Integration.Tests/P03MigrationFixture.cs`, `tests/Janaki.Integration.Tests/P03PersistenceFallbackTests.cs`, `tests/Janaki.Integration.Tests/PostgreSql18P03SchemaTests.cs`: reconcile test fixtures and schema assertions without dropping accepted checks.

Batch 2 vs historical P03 overlap audit: Clinic.UI/_Imports.razor equal; PostgreSql18OfflineCopyBoundaryTests.cs P03 equals develop, Batch 2 has delta; Clinic.Client/Program.cs differs across all three. This is a key composition seam. Retain the accepted public site and disabled live intake; no source or operational behavior transfer by assumption.

### Proposed future execution batches (require separate explicit implementation authority)

| Batch | Functional objective | Acceptance before advancing |
|---|---|---|
| R0 | Freeze exact develop, conditional P03 and Batch 2 reference; classify complete path/blob inventory by module, fixture, accepted-only change or held behavior | Reverify anchors and CI; review approved file allowlist; new isolated implementation branch from accepted develop only; no bulk cherry-pick or merge |
| R1 | Reconcile eligible accepted patient, catalogue and appointment contracts/storage/use cases against current foundations | Module boundary and contract checks; PG18 migration parity, collision, atomic transactions, permission and audit regressions; no held recovery migration or writes beyond separately authorized synthetic scope |
| R2 | Reconcile authorized connected synthetic clinic/patient, appointment reviews, mobile and administration flows | Exact scoped role behavior, patient/slot handoff, lifecycle previews, original/proposed slot, 320px and keyboard regressions; no production identity, real API integration, actual appointment write or availability claim |
| R3 | Integrate only approved public-site regression expectations and test harness while preserving separate site database, no live request bridge | Public request deny-by-default, fixture receipts, responsive and CI checks; preserve developer/release boundaries |
| R4 | Review and test new exact isolated candidate, not by inheriting test counts | SS-STD-001 format, build, 10-line methods, analyzers, architecture, targeted and full integration on disposable PG18, hosted WASM/Chromium responsive checks, meaningful coverage, retained request/no-cache and existing access checks; independent review and explicit owner acceptance |
| HOLD | Offline recovery and normal app activation, including recovery-specific migration/assets/contracts and real clinic bridge | Independent qualified E06 exact Rev 3 assessment; separate owner authority; actual WP06-AT-04/full AT-12; other mandatory architecture/field gates; distinct WP06–08 acceptance; no merging or deployment implied |

R0 classification here is planning evidence only, not the final implementation file allowlist. R1–R4 require a new isolated implementation authorization and must not imply P03 8/8 acceptance. Use bounded source-level reconciliation with accepted baseline contracts; avoid copying historical modules, relaxing permissions or replacing working CI. Stop on contradictory contracts/migrations, security or clinical policy requiring a decision.

## 3. P04 — clinical development readiness (all application work held at D08)

Existing Clinical module is a .NET 10 registration/status skeleton with only a Contracts reference; do not present it as a working clinical-records system. Implement by extending the module after accepted P03 reconciliation and decision-specific sign-offs. Controlling plan: [P04 Rev 0.6](https://github.com/Shiva721254/janaki-dental/blob/474f39bf03c69ca4330aa4f45cdb8cec62170e2a/docs/P04-PREPARATION-AND-ACCEPTANCE-PLAN.md). 80 planned scenarios (68 + 12), not executed.

| WP | Proposed implementation order and functional evidence |
|---|---|
| 01 | Closed clinical domain/application/repository interfaces, contract boundary, schema and atomic audit; PG18 migration parity and permissions |
| 02/03 | Parallel medical history revisions and dentist-approved adult/primary tooth chart event history; validate approved terminology and state distinctions |
| 04/05 | Patient-linked visit drafts/finalization, multi-visit treatment plans and minimal approved cross-module summary; test state transitions, access, provenance |
| 06/07 | Parallel corrections and paper-history provenance, protected synthetic images after D04/D05; preserve immutable originals and verify private access |
| 08 | Offline visit-note draft only after D06, E06 and field gates; no historical image cache; no activation now |
| 09/10 | Role/record-level authorization and audit tests incrementally, exact SHA CI, actual PG18/HTTPS/WASM, browser usability, qualified dentist and separate owner acceptance |

D01 clinical role matrix/V16; D02 history vocabulary; D03 chart notation; D04 visit/correction/retention; D05 imaging; D06 offline boundary; D08 separate owner implementation authority after prerequisites. D07 already closed (billing P05; prescriptions excluded). Do not reinterpret prior general consultation as decision-specific evidence. Reuse [D01/V16 specialist form](https://github.com/Shiva721254/janaki-dental/blob/e9f6483fefd9e0b4e95b987b4e522005c0352e54/docs/P04-D01-V16-SPECIALIST-EVIDENCE-FORM.md) and consolidated questionnaires. No fabricated clinical policy or tests executed.

## 4. P05 — billing development readiness (all application work held at B10)

Existing Billing module is a status/DI skeleton, not a financial system. Booking-specific patient and catalogue ports do not establish financial authority; provisional access permissions are not B03/B05/B07 approval. Controlling [P05 plan](https://github.com/Shiva721254/janaki-dental/blob/cf1562ff645f5e61d9da1ce53194c704d7f67fd4/docs/P05-PREPARATION-AND-ACCEPTANCE-PLAN.md).

| WP | Proposed functional outcome | Existing planned tests |
|---|---|---|
| 01 | Approved exact NPR monetary rules, contracts, schema and sequential transaction scope | T01–05 |
| 02 | Draft/issued invoices, server-assigned numbering, frozen prices, retry/concurrency | T06–12 |
| 03 | Manual cash/QR payment recording, partial balances and duplicate handling | T13–21 |
| 04 | Immutable original and discount/reversal approval flow | T22–27 |
| 05 | Role-filtered responsive receipt, payment history and QR reports | T28–31 |
| 06 | Eligible issued-bill offline recording and provisional receipt only after B06/E06 and field gates | T32–40 |
| 07 | Record-level access, permission, audit and isolation incrementally with each slice | T41–44 |
| 08 | Fresh-MFA protected full cross-module export, not billing-only substitute | T45–48 |
| 09 | Disposable restore proof including balances, numbering, image inventory and operation IDs | T49–52 |
| 10 | Exact SHA CI, meaningful billing line coverage >=80%, method limit, actual PG18/browser/WASM and qualified acceptance | T53–58 |

B01–02 Nepal accountant + owner (money/invoicing); B03–05 accounting/operations/owner (roles, allowed methods, duplicate/credit/reversal rules); B06 architect/security/operations (offline E06/field boundary); B07 privacy/accountant (full export); B08 operations/security (backup/restore); B09 architect after accepted P03/P04 (contracts); B10 separate owner implementation go after P03/P04 formal acceptance and B01–09 closure. All ten remain pending. No payment initiation, provider/gateway, bank verification, real transactions, invented Nepal financial policy or actual export.

## 5. Parallel decision/verification lanes and stop conditions

- P03 owner: separate bounded source-reconciliation implementation approval (R0–R4 only, no recovery activation, merges, deployments or new formal acceptance) after path review.
- Qualified independent E06 human reviewer: exact Rev 3 design disposition and unchanged specialist intake. Owner-reported verification is useful scoped evidence, not a substitute for specialist sign-off. No reviewer has been hired or contacted here.
- Clinic operations/dentist: V16 two-source role confirmation, V18 field connectivity/device evidence, D01–D06. Do not infer patient permissions or vocabulary; D08 is distinct.
- Nepal accountant/operations/privacy/architect: B01–B09; B10 distinct.
- QA: independent exact-head CI for future source changes, device/installed PWA OFF-02 and OS reboot OFF-05, manual auditory assistive technology; do not claim full WCAG or field evidence.
- Public/ops: P06 WP08/R9, WEB-01 and real media/TLS, OP-02 written provider/immutable backup evidence, P07 release authority, production key handling/restore and breached-password review all retained. No live integration, clinic bridge, clinical/billing operations, native app expansion, real data, credential/provider changes, merges or deployments.

SS-STD-001 v1.0, applicable MVC, SOLID/DRY and strict <=10 physical implementation lines for handwritten methods/tests remain mandatory. Focus on meaningful functionality, not cosmetic batches. The preparation does not change any controlling gate, policy, clinical role, financial rule, or acceptance. Estimate only after scope of R1–R4 is confirmed; historical V21 3–6 working weeks conditional on timely decisions is not a promise or countdown. 
