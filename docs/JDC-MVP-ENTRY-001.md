# JDC-MVP-ENTRY-001 — clinical and billing implementation-entry checklist

29 December 2026 | Readiness preparation only | No application implementation authority.

## Baselines and disposition

Accepted `develop`: `e9f6483fefd9e0b4e95b987b4e522005c0352e54`, unchanged. Exact isolated MVP candidate `e6d01abc3ed0f71ead858dbdde26973cbe40a327`, unchanged; [quality CI 52423767881](https://github.com/Shiva721254/janaki-dental/actions/runs/52423767881) and [actual WASM browser CI 52423767924](https://github.com/Shiva721254/janaki-dental/actions/runs/52423767924) reverified successful (781/781 .NET, 204/204 browser, 5/5 jobs). These results belong to the exact candidate, not this preparation record or a formal phase acceptance. Windows WASM task-host limitation remains open.

Independent parallel read-only reviews of P04, P05/admin/catalogue and P03/appointments/mobile/P06 found no additional substantive authorized unblocked functional defect. Normal clinic root remains P01 foundation; synthetic workspace is Debug + exact loopback only; do not activate normal clinic, broaden request scope or introduce persistence/mutations. ClinicalModule and BillingModule are foundation schema/status descriptors, not implemented clinical or fiscal functionality. No new phase code or tests executed in this batch.

Authority: [JDC-MVP-STRATEGY-001](JDC-MVP-STRATEGY-001.md), [FASTTRACK-004 handover](JDC-FASTTRACK-004-COMPLETION-HANDOVER.md), [canonical questionnaire](JDC-OWNER-AND-SPECIALIST-DECISION-QUESTIONNAIRES.md), [P04 Rev0.6 @474f39bf](https://github.com/Shiva721254/janaki-dental/blob/474f39bf03c69ca4330aa4f45cdb8cec62170e2a/docs/P04-PREPARATION-AND-ACCEPTANCE-PLAN.md), [P05 Rev0.1 @cf1562ff](https://github.com/Shiva721254/janaki-dental/blob/cf1562ff645f5e61d9da1ce53194c704d7f67fd4/docs/P05-PREPARATION-AND-ACCEPTANCE-PLAN.md). This checklist indexes existing requirements; it does not revise them.

## 1. Entry decision checklist — private specialist returns

| Gate | Required outcome before advancing | Disposition |
|---|---|---|
| E06 | Distinct documentation-review and qualified specialist verdicts (same independent qualified human may cover both if both verdicts, competence and independence are recorded), exact Rev3 `a31a20224db0229907d82c40a75679c5a16122d6` row-level PASS/HOLD, evidence/rationale, limitations, residual risks and required corrections at [intake @73640a0](https://github.com/Shiva721254/janaki-dental/blob/73640a0b515e0a25c68169393edbe81ac6231782/docs/P03-E06-SPECIALIST-REVIEW-INTAKE.md) | HOLD |
| P03 | Separate owner recovery authority after design disposition; actual WP06-AT-04/full AT-12; independent exact-candidate review; separate formal WP06–08 acceptance | 5/8; held |
| D01 + V16 | Qualified dentist + clinic operations/owner exact record-level role and assignment scope, permitted/denied activities, minimum reception summary, coverage and assistant boundaries; two-source role evidence | Open |
| D02 | Dentist-specific minimum history fields and state vocabulary, who can record/correct, required display | Open |
| D03 | Dentist adult/primary FDI preference confirmation, notation/surfaces/vocabulary/correction semantics; owner preference alone is not specialist evidence | Open |
| D04 | Dentist + owner draft/final lifecycle, correction lineage, historical paper provenance and retention | Open |
| D05 | Dentist + owner image type/limits/fidelity/access/retention, provider requirements separately held | Open |
| D06 | Dentist + architecture/security/owner concurrence on exactly permitted offline scope and E06/field prerequisites | Open |
| D07 | Billing remains in P05; prescriptions separately excluded | Closed (unchanged) |
| D08 | Explicit owner implementation authorization after accepted exact P03, E06 disposition, D01–D06 specific review and architectural reconciliation | HOLD |
| B01–B02 | Qualified Nepal accounting evidence for currency scale/rounding, tax/wording, authoritative numbering policy/issue date/cancellation | Open |
| B03–B05 | Operations/owner/accountant role scope, payment/credit and duplicate-ref policy, adjustment approval/corrections | Open |
| B06–B08 | Appropriate architecture/security/operations/privacy/accounting evidence for offline policy, controlled export and backup/restore | Open |
| B09 | Architect + owner reconcile contracts and exact formally accepted P03/P04 baselines | Open |
| B10 | Explicit separate P05 implementation authority after applicable B01–B09 and prior accepted phases | HOLD |

Do not publish reviewer names, registration identifiers, signatures, patient data or secrets. Privately return exact decision ID/revision, qualified role and qualification evidence, date, independence/conflict status where applicable, explicit allowed/denied/conditional or PASS/HOLD, evidence/rationale and limitations. The existing questionnaires remain the forms to complete. Market research, owner product choices, generic positive reviews and AI output do not provide specialist sign-off. No reviewer contacted, no qualifications verified, no gates closed.

## 2. First P04 online vertical slice (only after D08)

All 80 canonical scenarios remain planned/not executed. Ranges below index the pinned plan, including overlaps; they do not narrow it.

| Batch | Deliverable/dependencies | Canonical acceptance IDs |
|---|---|---|
| C1 | WP01 contracts/schema/transaction foundations; accepted P03 and D01–D06 | T01–06, T69–72 |
| C2A | WP02 structured medical history; independently develop after C1 and D02 | T07–12, T78 |
| C2B | WP03 adult/primary chart and finding history; parallel after C1 and D03 | T13–18 |
| C3 | WP04 visit and draft/final lifecycle; C2A/B | T19–24 |
| C4 | WP05 plan and minimal summary contract; then WP06 immutable corrections/paper history after prerequisite packages and D04 | T25–35, T78 |
| C5 | WP07 private imaging per D05; independent once visit linkage exists | T36–41 |
| C6 | WP08 approved offline scope only after required gates; no implementation now | T42–54, T73–77 |
| C7 | WP09 permissions/audit incrementally throughout; final review after required packages | T55–60, T70–71, T73 |
| C8 | WP10 full exact-SHA clinical acceptance, all prior regressions, clinician and owner evidence | T61–68, T79–80 |

Exact candidate contract reconciliation before new implementation branch: `Janaki.Contracts/P03ModuleContracts.cs` normal `IPatientSummaryPort.FindAsync` and `ITreatmentCataloguePort.FindAsync` vs booking-only variants; `PatientManagementContracts.cs` assignment port (not itself authorization); `AppointmentContracts.cs` appointment read/linkage (no mutation implied); `AccessContracts.cs` authorization and activity audit; `ClinicTransactionContracts.cs` sequential transaction participation, no nested/parallel callbacks. Never use booking-specific lookups or a general permission alone as clinical authority. Cross-module dependencies only through approved Contracts, thin controllers, interface-backed services/repositories and audit within the approved transaction model.

## 3. First P05 basic billing vertical slice (only after B10)

All 58 canonical scenarios remain planned/not executed. No invoice or tax policy inferred.

| Batch | Deliverable/dependencies | Acceptance IDs |
|---|---|---|
| F1 | WP01 contracts/exact money/schema, accepted P03/P04, B01–B03/B09 | T01–05 |
| F2 | WP02 draft/issue, frozen authoritative line amounts/server numbering (B01–02) | T06–12 |
| F3 | WP03 manual payment recording, authoritative balance/history and QR reference under B03–04; no gateway | T13–21 |
| F4 | WP04 auditable adjustments/reversals under B05 | T22–27 |
| F5 | WP05 role-filtered bill/receipt/report UI, only approved wording | T28–31 |
| F6 | WP06 offline only after B06/E06 and field gates | T32–40 |
| F7 | WP07 role/record checks and audit incrementally, no inferred permissions | T41–44 |
| F8 | WP08 export under B07 and WP09 restore under B08, complete cross-module inventory | T45–52 |
| F9 | WP10 full exact-SHA acceptance, accountant/clinic and owner evidence | T53–58 |

Reconcile patient/catalogue normal scoped contracts, minimal accepted P04 clinical reference if approved, `IClinicClock`, sequential `IClinicTransactionScope` and audited transaction boundaries. Existing provisional BillingPaymentWrite/BillingDiscountOrReversal/ExportFull permission constants are not approved issuance, per-record financial authority or tax policy. Existing sync payloads do not implement billing operations; no offline expansion now.

## 4. Verification and gate preservation

When each separate phase is authorized, freeze exact accepted parent and relevant clinical/accounting decisions before coding; plan actual unit, architecture, synthetic PG18 integration and browser evidence on that candidate. Enforce SS-STD-001 method limit, separation, exact decimal (as approved), no-store boundaries and fail-closed meaningful coverage (all prior module floors retained, new module 80% minimum). No planned test is an executed result. Do not copy test counts from other commits.

Keep V16/V18 two-source role/connectivity/device evidence, OFF-02/05 manual installed-device persistence/reboot, OP-02 provider/key/backup guarantees, P06 WP08/R9/WEB-01/real content/media/TLS/manual auditory, production key handling/restore and breached-password review, P07 separate authority all open as applicable. Online-first prioritization does not remove any offline acceptance obligation. No actual clinic/public bridge, new operational availability or appointment writes, recovery activation, real patient/financial data, live integrations, merges or deployments.

**Next action:** collect private decision-specific evidence for E06, D01–D06 and B01–B05 in parallel, arrange remaining cross-cutting decisions and field evidence separately. Reconcile and obtain phase-specific authority before application code. Do not create cosmetic development iterations as a substitute for held functionality.
