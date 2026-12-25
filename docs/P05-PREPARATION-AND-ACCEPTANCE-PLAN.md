# P05 — Billing, payment recording and backup/export preparation
**JDC-P05-PREP-001 rev 0.1 | 25 December 2026 | design proposal only**

## 1. Scope and approval boundaries
Sources: approved owner source document, physical pages 14–17, 20–21, 147–150, 152–153, 156–161; JDC-ARCH-001 rev 1.0; roadmap; AGENTS.md; SS-STD-001 v1.0 pinned at `5fcd88a646e4b869c2d71b426580175b7aa2eee9`; P04 D07 owner-approved separation. Planning reference exact P03 candidate `a9b4d4eb39fa95f3c83b2c27d2ef64377011417f`; reference is not proof of formal acceptance. P03 E06 and P04 gates remain open. No P05 implementation authorized; no application code, migrations, CI modifications, real data, real transactions, provider setup, deployment, outreach, fieldwork or merge. Reconcile this draft against accepted P03 AND P04 exact baselines before implementation; do not broaden previous scopes. No tax/legal compliance claim; seek qualified Nepal-specific accounting/legal review before approving invoice or retention rules.
- R14: bill, part payment, current balance; R22: record payment previously made by QR and payment reference, list QR-paid bills. No payment initiation, real QR collection, bank verification, gateway, merchant integration or bank credentials in v1.
- R16: usable independent backup and full export, cross-cutting; R17: approved offline payment recording with clearly temporary receipt, final bill numbering server-only; R6/R15 permission and audit; R18/R19 English and Western first. Existing architecture includes discount/reversal with explicit approval; details not yet approved as product policy. Do not silently add online payment, invoicing integrations, financial accounting ledger/ERP, refunds through payment providers, automated diagnosis, prescriptions, or SaaS capabilities.
- Currency NPR, exact decimal, UTC events with Asia/Kathmandu display; dates and fiscal reporting conventions require owner/accountant review. Authorized clinic personnel record their own financial facts; no real records for development.

## 2. Proposed work packages
| WP | Proposed deliverable | Prerequisite | Evidence |
|---|---|---|---|
| WP01 | Billing module contracts, exact-money domain, schema/transaction foundation | Accepted P03/P04; B01–B03/B09 | Domain/architecture/PG18 tests |
| WP02 | Draft/issued bills, immutable price snapshots and server number allocation | WP01; B01/B02 | Exact line amounts, concurrent numbering |
| WP03 | Cash/QR and approved payment-recording methods; balance and payment history | WP02; B03/B04 | Partial/split payment, duplicate and concurrent tests |
| WP04 | Discount and reversal request/approval, immutable correction ledger | WP02–03; B05 | Audit/privilege and append-only tests |
| WP05 | Role-filtered billing UI, statement, receipts, QR list/report | WP02–04; B01/B04 | Accessible staff workflows; no bank claims |
| WP06 | Encrypted offline payment recording and reconciliation | WP02–05; B06; E06 dependency | Actual browser/API/PG18/HTTPS/WASM evidence |
| WP07 | Permissions, audit and data minimization across billing | WP01–06; B03/B05 | Full role/record matrix and audit |
| WP08 | Protected full export and synthetic export verification | Approved cross-module export contracts; B07 | Openable archive, manifest, authorized export |
| WP09 | Synthetic backup/restore and financial reconciliation | WP08; B08; prior module inventories | Isolated restore, financial/operation-ID verification; no provider activation |
| WP10 | Full regression, actual browser staff E2E, qualified finance review, owner gate | All | Exact SHA CI and written scope acceptance |

WP01 precedes coding. WP02/03 core before UI and offline. WP07 permission checks run incrementally rather than last. WP08/09 cross-cutting require confirmed P04 image/clinical export inventory; cannot fake full export or substitute a billing-only dump. No implementation authorized.

## 3. Architecture and interface boundary
```mermaid
flowchart TD
 UI[Blazor clinic UI] --> API[Clinic API]
 API --> App[Billing application services]
 App --> Domain[Money, billing and payment invariants]
 App --> Repo[Focused billing repository interfaces]
 Repo --> DB[(PG18 billing schema)]
 App --> C[Janaki.Contracts]
 C --> Patients[Patients summary]
 C --> Catalogue[Catalogue treatment/price reference]
 C --> Access[Access and audit]
 C --> Clinical[Approved minimum clinical completion summary if required]
 UI --> Offline[Existing encrypted offline core]
 Offline --> API
 Export[Cross-cutting authorized export/restore coordinator] --> C
```
Reuse existing net10.0 Janaki.Modules.Billing project, not new duplicate service or microservice. Public website cannot access finance/clinical API, storage or audit; no billing data flows back into other modules in v1. Billing owns bills, payment and discount/reversal data. Patient and catalogue lookups through IPatientSummaryPort and ITreatmentCataloguePort subject to live actor/record checks. Do not use booking-only access as financial authority. Clinical may supply only a deliberately approved completed-treatment reference through Contracts if required (P04 design is still open; no new dependency now). No diagnosis, notes, allergy or image copied into billing. Original source mentions DB checking patient existence, but P03 implements module-boundary reference checks instead of cross-schema FKs; architect reconcile this apparent difference in B09, do not introduce new cross-schema FKs or direct repository access on assumption.
- Presentation thin endpoints, DTOs and UI components; Application interfaces for issue, payment, adjustments, query and export orchestration. Domain owns money invariants; focused repository ports for persistence; Infrastructure implementations, composition-root DI; no IQueryable leak, no generic CRUD repository, no domain framework dependence. Async/cancellation for I/O. Use existing IClinicClock, IClinicTransactionScope (one sequential operation; no nested/parallel callbacks), audit and sync infrastructure. Keep author/transmitter attribution truthful; inspect actual accepted baseline before extending existing sync contract.
- Access: authenticated active registered device/session, role permission AND per-record policy, operations before replay. Existing BillingPaymentWrite / BillingDiscountOrReversal permission constants are not approval of any wider policy. No-store, CSRF, safe bounded queries and errors; protect all read and write paths including reports and exports.

## 4. Logical schema proposal (not SQL)
All identifiers UUID, currency explicitly NPR, exact numeric amounts consistent with accepted money scale/limits (proposal 2 decimal places; align to P03 catalogue and accountant B01). Positive BIGINT row version and exact string transport at JS boundary. Use same-schema constraints and atomic transaction boundaries; cross-module references through approved ports. No hard delete of issued bills/payments/reversals through normal runtime. Table names illustrative:
| Aggregate/table | Fields / invariant |
|---|---|
| billing.bill | bill_id, patient_id, optional approved visit/reference, state (draft/issued; cancellation via approved correction), server bill_number nullable until issued, currency, issued_utc/recorded_utc, row_version; immutable issuance facts, unique bill number |
| billing.bill_line | line_id, bill_id, optional treatment_id, approved label snapshot, exact unit_price, quantity and calculated line amount per B01; preserve issued snapshot when catalogue changes |
| billing.bill_number | server-only allocation state/sequence appropriate to approved numbering scope; no client-issued final number; unique constraint and concurrency evidence; treatment of legal numbering gaps B02 |
| billing.payment | payment_id, bill_id, amount, payment method, recorded QR reference only when relevant, received date/recorded UTC, author and source, immutable; no automatic bank confirmation or external transaction |
| billing.adjustment_request | adjustment_id, bill_id, reason, requested change, requestor, proposed/approved/rejected state, reviewed actor/time, row_version; no balance effect before approval |
| billing.adjustment_event | immutable approved discount or reversal event, original reference, signed business effect by explicit type, author/approver/reason/time; no mutation/deletion of original payment; no double reversal, limits approved by B05 |
| billing ledger projection | calculated total, net paid, outstanding balance from issued facts and approved adjustment events; one authoritative derivation/transactional projection, not unrelated mutable totals |
Export and backup are cross-cutting services, not another clinical/financial module. Manifest and export audit metadata may use existing approved operational boundary; no financial data in technical logs. All schema, indexes, grants and migration inventory remain proposals. Add migration parity and rollback/retry evidence after implementation approval.

## 5. Financial invariants and examples (synthetic only)
- Server recomputes quantities, prices and discounts; never trusts client-supplied total or current catalogue price as issued bill authority. Distinguish current quote from frozen line snapshot. Proposed baseline: NPR-only, exact Decimal/NUMERIC, no binary floating point; reject invalid scale/negative/overflow or unsupported currency at boundary, choose explicit rounding policy B01 when multiplication/tax requires it. No arbitrary assumed VAT, fiscal-year number format, tax rate, regulated invoice fields or legal retention period.
- Issued amount = sum approved line amounts minus approved discounts plus only accountant-confirmed additional adjustments/tax if applicable. Net recorded paid = sum recorded payment events less approved payment reversals. Outstanding = issued payable minus net recorded paid. Any credit or overpayment policy (record positive credit vs reject excess for this scope) must be approved in B03. No negative outstanding falsely shown as debt or unrecorded amount silently lost. Keep credits/refunds excluded unless explicitly approved; distinguish physical payment reported from accepted server ledger record.
- Fictional bill NPR 9,000.00; payment NPR 3,000.00; remaining NPR 6,000.00. Second payment NPR 6,000.00; balance NPR 0.00. Approved full reversal of the second payment returns balance to NPR 6,000.00; original payment remains. If approved discount NPR 500.00 on original bill before second payment, payable NPR 8,500.00, payment 3,000.00, balance 5,500.00. These are arithmetic examples, not clinic tax/discount rules or real transactions.
- Online/offline payment concurrency: authorize, validate expected bill version and amount, ensure identical operation replay returns existing outcome with current authorization, changed payload is rejected, and balance update/business fact/receipt/audit commit atomically. Two devices recording money against the same bill cannot silently overapply; preserve queued conflicting factual report as unresolved (not a dropped real receipt). Clarify duplicate QR references: reference alone is not reliable proof of identity or uniqueness; confirmed business rule and stable operation/payment UUID are distinct. Never claim payment settlement by bank.
- Bill state draft/issued, paid indicator derived from authoritative balance, not mutable independent status; issued corrections through approved immutable events. Number assignment only on authorized server issuance, never temporary number reused as official invoice. Review numbering scope, gaps, cancellation and restore reconciliation B02. No issuance while disconnected unless distinct unnumbered draft proposal approved; default online issue, offline payment of an eligible already-issued bill only.

## 6. Permission and audit proposal (V16 unresolved)
Draft architecture identifies reception as payment recorder, admin/owner as discount/reversal approvers, owner as full export role with fresh MFA. Treat as provisional and deny unknown rights. Clarify issue/read/report scope, financial record access by other roles, multi-role separation and maker/checker rules with owner/clinic accountant (B03/B05/B07). No clinical privileges from financial access.
| Capability | Reception | Dentist | Assistant | Admin | Owner |
|---|---|---|---|---|---|
| Draft/issue bill and view assigned billing record | Proposed, scope unresolved | Deny | Deny | Deny pending explicit policy | Deny pending explicit policy |
| Record cash/QR payment | Proposed allow on eligible bill | Deny | Deny | Deny pending explicit policy | Deny pending explicit policy |
| Request discount/reversal | Pending B05; default deny until approved | Deny | Deny | Pending | Pending |
| Approve discount/reversal | Deny | Deny | Deny | Proposed allow | Proposed allow |
| Financial reporting and export | Separate approved minimal reports only | Deny | Deny | Deny pending explicit report policy | Full export proposed only with fresh MFA and approved policy |
Each allowed action requires active identity, explicit permission, record eligibility, scope and audit. Validate maker/checker including same-person/multi-role; do not silently infer two-person workflow or permit self-approval until policy approved. Audit actor, action, resource ID, outcome, UTC and transmitting identity for offline with existing trusted orchestration. No patient names, raw references, health/financial details, keys or tokens in diagnostic logs. Denied actions audited safely according to existing policy; business/audit/sync atomic. Prevent unauthorized reports, exports, conflict responses and indirect data exposure.

## 7. Proposed endpoints (not frozen; no code)
All relative to /api/v1/billing; exact status/DTO/authorization conventions reconciled against accepted baseline. No-store, safe paging, CSRF, exact Decimal-to-string at browser boundary, expected versions and immutable operation IDs. No information leak via denied IDs or errors. No public website integration.
| Method/path | Responsibility |
|---|---|
| GET /patients/{patientId}/bills | Authorized bounded list; no health record |
| GET /bills/{billId} | Bill details, exact balance/history |
| PUT /bills/{billId} | Draft create/update with expected version |
| POST /bills/{billId}/issue | Server verification, atomic number and issue |
| PUT /payments/{paymentId} | Record payment against approved eligible bill using immutable ID and expected version |
| GET /bills/{billId}/payments | Authorized payment/reversal summary |
| POST /bills/{billId}/adjustments | Request approved correction type; no effect yet |
| POST /adjustments/{adjustmentId}/approve | Authorized approval and immutable effect |
| POST /adjustments/{adjustmentId}/reject | Authorized rejection, no effect |
| GET /reports/qr-payments | Authorized bounded manual QR records; not bank verification |
| GET /bills/{billId}/receipt | Official issued bill/accepted payment rendering; temporary offline receipt clearly separate |
Use existing /api/v1/offline-copy and /api/v1/sync/operations with a reviewed typed billing participant and compatible minimal role projection. Existing P03 DTO/mutation types have no billing payload; do not append it indiscriminately to reception copy or create parallel unencrypted sync. Cross-cutting export endpoint boundary subject to B07, fresh MFA, audit and approved privacy scope; not in public website and not a new billing-only authorization hole.

## 8. Offline financial workflow
R14/R22/R17 and source approved offline payment with temporary receipt. Use existing role-filtered seven-day encrypted foundation, scoped account/device/partition, idle and hard unlock policies, cross-tab coordination, no clinical payload in reception. Existing P03 E06 recovery remains open; no recovery provider/release activation. Do not assume all offline actions are safe. Allow recording of previously received payment on an eligible cached issued bill only when B06/policy approved; no new official bill number, discount/reversal, final export or online payment processing offline. Cache minimal authorized billing projection (issued bill and financial state necessary for workflow); avoid full financial archive. Visible as-of, stale, pending/accepted/conflict and receipt type. Temporary receipt explicitly provisional/not server-confirmed; does not imply bank settlement. If a patient already made payment while network is down, preserve factual input as a sealed pending operation; do not ask them to pay again on ambiguous sync status. On reauth/reconnect validate permissions and current version before replay, canonical payload and signed receipt; do not accept forged/mismatched identity or update server state twice. Stale/overpayment/duplicate conflicts remain sealed/visible until approved reconciliation. No silently modifying facts or forcing a payment. Protect pending state under lock/eviction/reload, account switch, cross-tab use and updates. No claim of actual OS durability; OFF-02/OFF-05/V18 remain open. Exact temporary receipt text and business process must be approved; no legal compliance claim.

## 9. Backup and export architecture
R16 and ADR-11 require full export and independent encrypted backup; prepare cross-cutting module-owned read/export ports and consistent snapshot/manifest. Synthetic only after approval. Full export must include all agreed data and original authorized image objects, not just financial CSV, with version/format/counts/integrity manifest and practical offline readability. Separate patient/clinical/financial files, apply privacy policy, access fresh MFA and authorized owner scope, secure delivery and audit; no emailing personal data or public URL. Use synthetic protected archive verification; no actual provider or cloud credentials. CSV or readable machine format plus documented schema/manifest proposal, guard spreadsheet formula interpretation and archive path handling. Export job failures must not produce falsely complete archive.
- Independent encrypted backup in a separately authorized European provider per ADR-11; do not select/provision it here. Source operational goals (proposed): provider database point-in-time recovery target 15 min and 4 working hours; independent nightly encrypted backup, 24-hour recovery point and one working day recovery time; retention/immutability/provider guarantees must be confirmed. Existing provider and production key/restore obligations remain open; validate only in synthetic isolated restoration. Never restore over production. Separate backup vs export permissions and recovery keys under approved operational ownership.
- Restore verification: restore isolated empty environment; verify bill/payment/adjustment counts, exact balances, numbering uniqueness and sequence state, sample original export/readable tables, image manifest/object integrity, audit continuity, and no duplicate processing for previously accepted operations. Recent retained receipts/pending operations may reconcile only through existing validated idempotency policy; no blind replay or invented data. Measure actual elapsed time and loss window, note limitations including unsent browser data. Do not claim provider disaster readiness based on local synthetic restore. P04 final clinical/image inventory and operational key/provider reviews are dependencies.

## 10. Minimum planned acceptance catalogue (not executed)
U unit; I actual temporary PG18/API; B actual browser+HTTPS/WASM/PG18; A architecture/migration; H qualified human review. All required cases with actual/expected, SHA, role, synthetic fixture, evidence path, environment/browser/version, date, limitations. No skipped required gate.
| ID | WP | Type | Expected outcome |
|---|---|---|---|
| T01 | 01 | A | Six closed modules; Billing only contract dependency, no clinical tables or public access. |
| T02 | 01 | U | Exact decimal parsing/serialization, scale, currency and overflow limits enforced. |
| T03 | 01 | U | Line amounts and totals exact under approved rounding; invalid quantity rejected. |
| T04 | 01 | I | Migration parity across app/test/Compose, repeatable; runtime cannot DDL or delete immutable records. |
| T05 | 01 | I | Invalid patient/visit reference or mismatched patient denied; no orphan. |
| T06 | 02 | I | Bill draft version changes safely; concurrent stale update conflicts. |
| T07 | 02 | I | Issuance validates authoritative line values; issued data frozen. |
| T08 | 02 | I | Concurrent bill issuance yields unique server numbers; no client number accepted. |
| T09 | 02 | I | Retried issue does not allocate duplicate bill; failed transaction no falsely issued bill. |
| T10 | 02 | I | Catalogue price/label change does not rewrite issued bill. |
| T11 | 02 | B | Staff sees draft vs issued and official number only after server issuance. |
| T12 | 02 | H | Qualified accountant confirms required invoice fields, numbering and rounding rules. |
| T13 | 03 | U | NPR 9000 – 3000 = 6000 exactly; split/exact full payment derives correct status. |
| T14 | 03 | I | Record payment once and retrieve authoritative balance/history. |
| T15 | 03 | I | Zero, negative, unsupported currency or invalid scale refused. |
| T16 | 03 | I | Excess amount/credit handled solely per approved policy with visible outcome. |
| T17 | 03 | I | Two concurrent payments respect latest balance/versions; unresolved report retained appropriately. |
| T18 | 03 | I | Same operation ID/same normalized payload idempotent; different payload refused. |
| T19 | 03 | I | QR reference required and validated under approved policy; no bank-verification claim. |
| T20 | 03 | I | Distinct QR operations evaluated under approved duplicate-reference policy; no false merge. |
| T21 | 03 | B | Record existing QR payment and show updated balance through actual staff UI. |
| T22 | 04 | I | Discount/reversal request has no balance effect before authorized approval. |
| T23 | 04 | I | Unauthorized/self-approval denied according to approved maker-checker rules. |
| T24 | 04 | I | Approve valid adjustment once with audit; original bill/payment immutable. |
| T25 | 04 | I | Duplicate/excessive reversal denied; exact balance restored after valid reversal. |
| T26 | 04 | I | Concurrent approval and payment resolve safely; transaction rollback preserves facts. |
| T27 | 04 | B | Explicit adjustment reason and separate original event history visible. |
| T28 | 05 | B | Official receipt and temporary offline receipt distinct, readable, accurate. |
| T29 | 05 | I | QR report lists authorized records only; no medical/financial leakage. |
| T30 | 05 | B | Keyboard, screen reader, zoom/mobile and non-color status for bill/payment. |
| T31 | 05 | H | Clinic/accountant confirms workflow and wording for receipts/report. |
| T32 | 06 | I | Role-filtered minimal offline copy no clinical data; no unauthorized financial partition access. |
| T33 | 06 | B | Actual disconnection and staff UI creates eligible pending payment and temporary receipt. |
| T34 | 06 | B | Actual reconnect/lost response: same operation recorded once with verified receipt and durable PG18 evidence. |
| T35 | 06 | B | Concurrent remote bill change yields visible conflict; original encrypted factual report preserved. |
| T36 | 06 | B | No official number, discount, reversal, or unauthorized operation while offline. |
| T37 | 06 | B | Account switch/idle/cross-tab lock clears financial data; pending ciphertext remains. |
| T38 | 06 | B | Expired/evicted/partially lost storage truthfully reported; no false accepted. |
| T39 | 06 | I/B | Blocked/expired session or forged receipt denied and pending retained. |
| T40 | 06 | B | Existing P03 clients/operations remain compatible after billing extension. |
| T41 | 07 | I | All billing routes × five roles × record eligibility and state; permitted/denied expectations. |
| T42 | 07 | I | Website, unauthorized modules, logs and errors expose no financial records. |
| T43 | 07 | I | Read, write, approval and export audit metadata only; bill/payment/sync/audit rollback consistent. |
| T44 | 07 | I | CSRF/session/permission/no-store enforced across all financial paths. |
| T45 | 08 | I | Unapproved export, stale step-up and unauthorized scope denied. |
| T46 | 08 | I | Complete synthetic export manifest with all agreed module tables/images, openable independently. |
| T47 | 08 | I | Interrupted export not marked complete; no public delivery or unsafe embedded content execution. |
| T48 | 08 | H | Owner and qualified reviewer verify readable export and secure delivery requirements. |
| T49 | 09 | I | Restore into empty isolated environment; counts, exact balances, numbering uniqueness and image checks agree. |
| T50 | 09 | I | Restore/replay previously accepted operations without duplicate financial effect; unresolved queue preserved. |
| T51 | 09 | I | Missing/inconsistent backup or manifest fail closed; actual restore time/loss measured. |
| T52 | 09 | H | Separate operational owner review; provider and physical durability not claimed. |
| T53 | 10 | A | Existing P00–P04 regressions and full CI preserved; Billing >=80% meaningful line coverage with fail-closed missing data. |
| T54 | 10 | A | C#/JS syntax-aware <=10-line methods, Release build zero warnings/errors, boundaries and migration parity. |
| T55 | 10 | I/B | Actual required P03/P04 and P05 live PG18/HTTPS/WASM tests; no skips, no substitute smoke-only claims. |
| T56 | 10 | A | Dependency/Gitleaks/reviewed action runtime/Docker/Compose gates pass without weakening. |
| T57 | 10 | H | Qualified clinic/accountant synthetic scenario review and owner acceptance with exact evidence. |
| T58 | 10 | A | Real billing data/payment gateway/production providers absent from development fixtures and configuration. |

## 11. Decision register
All pending, except P04 D07 confirmed boundary (billing P05/prescriptions excluded). Do not ask owner to invent accountant or legal decisions. No outreach authorized. One consolidated non-identifying review is preferable.
| ID | Required decision and recommended default | Reviewer / gate |
|---|---|---|
| B01 | Approved NPR scale/rounding, line quantities/price/discount/tax fields and receipt/invoice wording; no tax rules inferred | Owner + qualified Nepal accounting adviser; WP01/02 |
| B02 | Confirm legal/business numbering scope, issue date, sequence gaps, cancellation and restore handling; final number server-only | Owner + accounting adviser; WP02 |
| B03 | Who may issue/read/payment-record on which bills, limits for overpayment/credits, accurate handling of payment conflicts; default deny uncertain scope | Clinic operations + owner/accountant, V16; WP03/07 |
| B04 | Allowed payment methods and manual QR recording/reference, duplicate policy, report access; no banking/gateway verification | Owner + clinic/accountant; WP03/05 |
| B05 | Discount/reversal maker-checker, approved limits, reason, correction and retention; immutable original, self-approval deny until resolved | Owner + accountant; WP04 |
| B06 | Offline eligible billed records, temporary receipt semantics and conflict recovery; actual E06 dependencies; V18/OFF-02/OFF-05 still open | Owner + architect/security + operations; WP06 |
| B07 | Full export scope/manifest and fresh-MFA owner delivery, privacy, retention and financial/clinical data boundaries | Owner + qualified privacy/accounting adviser; WP08 |
| B08 | Independent backup, restore/time goals, operational ownership, key/provider evidence; no provider selected here | Owner + operational/security reviewer; WP09/P07 |
| B09 | Resolve cross-module reference policy, exact P03/P04 accepted baselines and minimal clinical reference (if any), architecture review | Architect + owner; WP01 |
| B10 | Explicit owner authorization of P05 code only once prior phases and B01–B09 appropriately resolved and plan reviewed | Owner; before P05 implementation |

## 12. SS-STD-001 and readiness
Preserve SOLID/DRY/KISS/YAGNI, applicable MVC/Razor conventions, interface-backed services/repositories, constructor DI, focused methods/handwritten tests <=10 physical implementation lines exactly per pinned standard, no statement packing, exact DTO mapping, cancellation, module boundary tests. No application source or CI edits now. During separately authorized implementation, add Billing to fail-closed 80% meaningful line coverage without reducing current or P04 floors, preserve required live P03/P04 tests, require actual billing live acceptance, and use reviewed immutable CI action runtime pins and existing security gates. Full evidence exact SHA; no skip or shortcut; no approval by fixture-only crypto test or legal assertion. All 58 scenarios are proposed, plus parameterized route and role permutations, not executed results.
- [x] Requirements/scope, ten packages, logical data/API design, financial/offline/backup/export invariants, 58 acceptance scenarios and pending decision list prepared.
- [ ] Qualified clinic/accounting/privacy and architecture review; B01–B09 resolved with concrete non-identifying evidence.
- [ ] Formal P03/P04 acceptance and actual dependency closure, including E06 disposition and retained operational obligations as applicable. Preserve gates; no scope waiver implied.
- [ ] Reconcile against final accepted source and contracts; explicit B10 approval before any P05 code.
- [ ] Separately review completed P05 evidence and authorize acceptance, not deployment.

This document is review-only and will not be merged into earlier work or used to start implementation. No real financial transactions, provider, application changes or new release rights.
