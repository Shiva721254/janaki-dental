# Nepal MVP — clinical/charting and billing entry evidence index

29 December 2026. Owner requested continued work in parallel, prioritizing clinical records, charting and billing while preserving every gate. Owner-level intent is recorded; no specialist signature, phase acceptance, D08 or B10 entry authorization is inferred. This is a review-only index, not a phase implementation or a replacement for existing completed research forms. No private identities, signatures, clinical records or financial data belong in the public repository.

## Pinned sources and scope

- [P04 preparation and acceptance plan, Rev 0.6](https://github.com/Shiva721254/janaki-dental/blob/474f39bf03c69ca4330aa4f45cdb8cec62170e2a/docs/P04-PREPARATION-AND-ACCEPTANCE-PLAN.md): 80 planned scenarios; no application code, contracts, migrations, tests or execution before D08.
- [P05 preparation and acceptance plan, Rev 0.1](https://github.com/Shiva721254/janaki-dental/blob/cf1562ff645f5e61d9da1ce53194c704d7f67fd4/docs/P05-PREPARATION-AND-ACCEPTANCE-PLAN.md): 58 planned scenarios; no application code, tests or CI activation before B10.
- [Canonical questionnaire](https://github.com/Shiva721254/janaki-dental/blob/e9f6483fefd9e0b4e95b987b4e522005c0352e54/docs/JDC-OWNER-AND-SPECIALIST-DECISION-QUESTIONNAIRES.md), [Nepal research reconciliation](https://github.com/Shiva721254/janaki-dental/blob/45a0eea94bbc111ec45016dd6d2830c095fb5633/docs/JDC-NEPAL-MVP-001-RESEARCH-RECONCILIATION.md), [construction readiness](https://github.com/Shiva721254/janaki-dental/blob/075f8b8e863db9e20a16a2a74f6dd9c2d1231d04/docs/JDC-NEPAL-MVP-002-CONSTRUCTION-READINESS.md). Review already-prefilled private forms; collect only corrections, explicit decisions and required evidence.
- Develop remains `e9f6483fefd9e0b4e95b987b4e522005c0352e54`; formal P03 remains 5/8; E06 and actual WP06-08 acceptance prerequisites untouched.

## Parallel track A — Clinical records and dental charting

Every listed row remains a research proposal awaiting decision-specific qualified review. Test IDs below are existing planned cases linked for evidence routing, not new/executed tests or an exhaustive reclassification.

| Decision | Work package / relevant planned cases | Proposed baseline and smallest required response |
|---|---|---|
| D01 | WP01/09; T04, T11, T28, T55–60, T70–71, T74 | Dentist + operations/owner + architecture as required: exact role/action/record permissions, current/historical/reassigned patient scope, assistant support, reception minimal summary, metadata only, explicit exceptions; reconcile actual V16 evidence. |
| D02 | WP02; T07–12, T78 | Dentist: approve/modify minimum history fields and Not Asked/Unknown/None Reported/Present vocabulary; authorized recorder/correction and uncertainty display; fictional example. No autonomous diagnosis or recommendations. |
| D03 | WP03; T13–18 | Dentist: FDI two-digit adult/primary/mixed notation proposal; exact tooth/surface/finding vocabulary, observed vs completed, absent vs unknown, append-correction and keyboard example. |
| D04 | WP04/06; T19–24, T30–35, T78 | Dentist + owner: draft/final authority and criteria, immutable record correction lineage/reason/actor/time, paper provenance and dates, retention/holds. |
| D05 | WP07; T36–41, T67 | Dentist + owner + architecture/provider review where required: file formats/caps and diagnostic fidelity, visibility, linkage, failed/incorrect attachments, retention. Synthetic adapter only after entry; OP-02 held. |
| D06 | WP08; T42–54, T72–77 | Dentist + owner + independent architecture/security: minimum offline data and note-draft boundaries; stale/conflict/expiry/attribution. E06, actual AT-04/full AT-12, V18 and OFF-02/05 remain dependencies. No recovery or image bytes activation. |

D07 already closed for scope (billing stays P05, prescriptions excluded). D08 remains held until qualified decision-specific evidence, exact accepted P03 and E06 disposition, independent architecture review, reconciled plan and explicit separate owner entry authority.

Execution order once authorized: WP01 first; WP02 history + WP03 charting can run in parallel after contracts freeze; WP04 visits; WP05 plans, WP06 corrections/paper, WP07 imaging as dependencies allow; WP08 only after its dependent gates; WP09 permission/audit incrementally; WP10 actual evidence and acceptance. No code generated here.

## Parallel track B — Billing and accounting

All B01–B09 remain proposals, not professional or fiscal approvals. Proposed monetary/technical defaults remain configurable and are not live fiscal advice or rules.

| Decision | Work package / relevant planned cases | Proposed baseline and smallest required response |
|---|---|---|
| B01 | WP01/02/05; T02–03, T07, T10, T12, T31 | Accountant + owner: actual PAN/VAT registration classification (no identifier in repo), service/retail catalogue, exact decimals/rounding, date-effective fee/tax configuration, operative current 2083 rules and invoice/receipt wording; one fictional invoice. |
| B02 | WP02; T08–09, T11–12 | Accountant + owner: authoritative server-only final unique serial, scope/fiscal dates, void/gaps/reprint/restore and applicable CBMS obligations. No real e-invoicing activation. |
| B03 | WP01/03/07; T05, T14–18, T41, T43–44 | Accountant + operations + owner: actual role/record permission matrix, partial/split, approved treatment of unapplied credit/overpayment, V16 reconciliation. |
| B04 | WP03/05; T19–21, T28–31 | Accountant + operations + owner: accepted manual cash/bank/QR reference methods, duplicate/unverified reconciliation, report scope; no gateway or bank verification. |
| B05 | WP04/07; T22–27, T41, T43 | Accountant + owner: maker/checker, explicit thresholds and roles, reason/audit, immutable credit/reversal and corrections; proposed no self-approval. |
| B06 | WP06; T32–40 | Owner + architecture/security + operations: online-first; separately approved eligible offline issued-bill payments, provisional receipt and reconciliation. E06/V18/OFF-02/05 held. |
| B07 | WP08; T45–48 | Owner + qualified privacy/accounting adviser: full cross-module export scope, manifest and original authorized image inventory, privacy/retention/fresh-MFA delivery. Limited financial-only export is not the full-export requirement. |
| B08 | WP09; T49–52 | Owner + operations/security: encrypted independent backup, restoration reconciliation, actual inventory, key ownership, cadence and targets. Reconcile separate provider and independent backup targets below. No provider/restore activation. |
| B09 | WP01; T01, T04–05, T53–56 | Independent architect + owner: exact formally accepted P03/P04 and minimal opaque reference contracts; no direct clinical table access, booking-as-billing authority or cross-schema FK proposal without architecture reconciliation. |

B10 remains held: B01–B09 appropriately resolved and plan reviewed, formally accepted P03 and P04, exact source reconciliation and separate owner authority. Do not start P05 coding as "online-only" workaround.

Execution order once authorized: WP01 contracts/foundation; WP02 billing and WP03 payment record; WP04 adjustments, WP05 UI/reporting per dependencies, WP06 offline only after gates; WP07 permissions incrementally; WP08 protected full export then WP09 isolated backup/restore; final acceptance. 58 cases planned, none executed.

## Two precise P05 reconciliation items

- **B07 export:** research draft's limited financial-only export is a possible scoped report/export; it cannot replace canonical R16/ADR-11 full protected cross-module export including agreed data and original authorized image objects and manifest. Owner/privacy/accounting and P04 inventory concurrence required; no uncontrolled export.
- **B08 recovery:** original plan §9 proposes provider PITR target 15 min recovery point / 4 working hours recovery time, and independent nightly encrypted backup 24h recovery point / one working day recovery time. Research draft proposes RPO 24h / RTO 4h. Treat as differing proposals, not a selected policy. Keep provider vs independent goals distinct and ask owner/operations/security for explicit quantitative approval. No provider selection, credentials or real restoration.

## Single evidence return rule (existing private forms)

For each decision: exact ID and pinned plan revision, qualified reviewer role/qualification evidence (private), date, explicit Confirmed/Conditional/Changes Needed/Hold, concrete allowed and denied conditions/limits, source/rationale, one synthetic example where relevant, unresolved items and required co-review concurrence. Only record non-identifying gate status in repository. Owner's willingness to sign does not replace dentist, accountant, architecture/privacy/security or two-source clinic operational evidence.

E06 independent exact Rev3 verdict and separate recovery authority, actual AT-04/full AT-12, V16 actual role evidence, V18 authorized actual clinic link/workstation measurements with two sources, OFF-02/05, OP-02, WEB-01, real media/TLS/manual auditory/device verification, P06 WP08/R9, production key handling/restore and breached-password review, P07 authority all remain open/held. No real data, real clinical/fiscal operation, live integrations, merge or deployment.

## Exact candidate CI evidence (29 December 2026)

Candidate `075f8b8e863db9e20a16a2a74f6dd9c2d1231d04`, unchanged feature source: [quality run 52593638502](https://github.com/Shiva721254/janaki-dental/actions/runs/52593638502) 4/4 jobs succeeded, 795/795 .NET (30 analyzer, 14 architecture, 154 unit, 597 integration), zero reported failures/skips. Coverage Access 96.32%, Patients 95.33%, Catalogue 88.61%, Appointments 97.54%. Docker image build, runtime smoke and PG18 Compose verification succeeded; no deployment. [Actual WASM/browser run 52593638493](https://github.com/Shiva721254/janaki-dental/actions/runs/52593638493) succeeded: 204/204 original HTTP 503 scenario and 204/204 companion malformed patient HTTP 200 scenario = 408 browser checks, each exactly 16 permitted fixture GETs and no external/write requests. Five hosted jobs total. These are exact candidate results, not formal P03/WP08 acceptance or P04/P05 test execution. Review branch is documentation-only, not a separately verified application build.


## 30 December 2026 — independent scope recheck and P06-AT09 local proof

- Rechecked remote develop against `e9f6483fefd9e0b4e95b987b4e522005c0352e54`: identical. Two independent read-only workstream reviews confirmed no distinct unexecuted P03 acceptance test outside the retained WP06–08/E06 and field-evidence boundaries; no newly unblocked P04 engineering task. The isolated candidate retains its prior exact CI evidence. No additional application or acceptance test execution is inferred.
- P03 critical path remains E06 qualified independent exact-design disposition, separate owner recovery authority, actual WP06-AT-04/full AT-12 and exact WP06–08 acceptance evidence. The retained prior CI reconciliation and field gates must not be bypassed. P04 D08 remains held pending those P03 entry dependencies, decision-specific D01–D06 evidence with qualified concurrence, independent architecture review, reconciled exact accepted baseline/plan, and separate owner authority. D07 remains closed. The 80 planned P04 scenarios remain unexecuted.
- New verified P06-AT09 evidence from the exact candidate public-site build slice, under existing WP01–07 synthetic authorization (plan R32/P06-WP06/P06-AT09 at `2410bcd19a0c6ea29afe1a1651244738e06d7650`): 46/46 public/build input Git blobs matched, seven missing export assets restored from verified blobs, cached local Release build succeeded with zero warnings/errors. Chromium 149.0.7827.55, fresh contexts, cache disabled, 1.6 Mbps (200,000 B/s each direction), simulated 100ms latency. Six routes at 320/360/375/1280px: **24/24** passed, 24,294–188,607 bytes transferred (decimal 200,000-byte budget), 1,023–1,823ms including network idle. 154 local HTTP GETs plus four internal zero-byte date-control resources; one separate health GET, no write or non-local HTTP requests, no page exceptions, broken loaded images or overflow. Initial local-only host-resolution preflight failed; corrected the test's own loopback exclusion while retaining external-request blocking. Local listener stopped. Desktop Home loaded all six service images; mobile below-fold lazy loading is not a full-scroll measurement. Local raw evidence and provenance retained privately in the isolated verification workspace, including P06-AT09-LOCAL-EVIDENCE.md, performance-results.json, candidate-inputs.json and build/preview logs.
- This is a local P06-AT09 performance observation, not formal P06 acceptance, real clinic/WEB-01/V18 evidence, full accessibility, actual P03 WP08 acceptance, P04/P05 execution or release authority. No held functionality, live integration, real data, deployment or merge. This update changes the review document only; no new application commit or CI result is asserted.
