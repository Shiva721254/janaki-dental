# JDC-P05 — Specialist decision evidence worksheet

**Status: OPEN / NOT EXECUTED — documentation-only preparation.**  
Reference baseline: `79b193194b7052d166db297601cd90bc50286624` (develop); P05 planning reference `cf1562ff645f5e61d9da1ce53194c704d7f67fd4` (review-only; not merged or accepted). This blank worksheet complements the existing questionnaire and plan by capturing **concrete review evidence and unresolved exceptions**, not by setting rules, writing new tests, or recording a sign-off.

## 1. Use and evidence safeguards

The project owner may route this worksheet to qualified Nepal accounting, privacy/legal, clinic operations, architecture and security reviewers as applicable. No external outreach has occurred. Each scenario below is fictional and a **paper discussion exercise**, not a software test, live transaction, clinic pilot or tax/legal recommendation. Do not copy real invoices, patient records, bank/QR references, identification numbers, financial records, credentials or sensitive attachments into Git. Use de-identified evidence references; retain actual authorized specialist evidence privately. A missing or disputed response stays OPEN; a specialist recommendation is not formal gate closure.

Review session date / time zone: ______  
Qualified reviewer role(s) and qualification evidence reference (private if sensitive): ______  
Applicable rule / source edition or effective date, where relevant: ______  
Current approved references and conflicting source notes: ______  
Review scope / exclusions: ______

## 2. Paper scenarios and expected decision evidence

Enter reviewer-approved proposed outcomes, rejected alternatives and exact wording or calculations where required. The scenario labels below are **worksheet identifiers only**, not changes to the canonical T01–T58 planned catalogue. Every response is blank/OPEN until the qualified reviewer supplies evidence.

| Worksheet scenario | Fictional facts / situation | Complete during review | Canonical trace |
|---|---|---|---|
| S1 — bill calculation and document | Proposed line quantities/prices and discounts; if fractional quantities are permitted, use a reviewer-supplied boundary example. | Currency/scale, allowed quantities and precision, rounding stage and worked example; applicable tax/adjustment treatment if any; mandatory invoice and receipt fields and exact wording; reasons for rejected cases. | B01; WP01/02/05; T02–03, T12, T31 |
| S2 — number allocation and correction | Two fictional bills issued concurrently; a draft is abandoned, an issued bill needs correction, and numbering must survive restoration. | Approved number scope, effective date/time rules, permitted gaps and cancellation lineage; distinction between abandoned draft, issued correction and restored sequence; documentary evidence. | B02; WP02; T08–12, T49 |
| S3 — split payment, overpayment and role boundaries | Use the draft plan's fictional NPR 9,000 bill / NPR 3,000 payment / NPR 6,000 remaining, then ask what should happen when disputed or excessive payment is reported. | Approve or amend the worked calculation under B01; determine credit/excess handling and unresolved factual report treatment; identify authorized roles, bill eligibility, restricted read/issue/record/report paths and the two V16 sources. | B03; WP03/07; T13–18, T41 |
| S4 — manual payment reference | Two fictional payment reports carry the same placeholder reference; one may be replayed and the other may be a distinct report. | Permitted methods; manual-reference format/required fields and duplicate-reference policy; permitted report visibility; distinguish operation replay from reference collision. No external payment initiation, bank verification or settlement claim. | B04; WP03/05; T18–21, T29, T31 |
| S5 — maker/checker correction | Fictional payment correction or discount is requested by an actor who also has an approval role. | Approved maker/checker restrictions, approval limits, reason vocabulary, authorized rejection/approval and immutable correction lineage; approved retention and repeat-reversal treatment. Keep self-approval denied pending decision. | B05; WP04/07; T22–27 |
| S6 — outage, temporary receipt and reconnect | An eligible issued bill is cached; a person reports already having paid during an outage; the server version changes or the response is lost. | Confirm eligible offline scope, temporary receipt wording and reconciliation responsibility; clarify pending/accepted/conflict distinction and duplicate prevention; explain how a disputed report remains preserved, without implying bank settlement or directing duplicate payment. Record cross-phase evidence references only; no offline gate is demonstrated by discussion. | B06; WP06; T28, T32–40 |
| S7 — export and restricted delivery | A fictional full export is requested by an owner with a stale step-up session; an export job is interrupted and images are required by the agreed inventory. | Approved minimal scope, manifest and privacy/retention rules, fresh-MFA and delivery rules, original image and clinical/financial separation, criteria for incomplete/failed export and authorized access. No real-data export. | B07; WP08; T45–48 |
| S8 — recovery and reconciliation | An isolated synthetic restore is proposed; an accepted payment, unresolved browser operation and server number sequence must be reconciled. | Approved RPO/RTO (or unresolved), restore acceptance measurements, backup/provider/key ownership and independent evidence requirements; distinguish browser-only unsent facts from persisted server records. No provider activated or restore executed. | B08; WP09/P07; T49–52 |
| S9 — module references | Billing needs to confirm a fictional patient/visit/catalogue reference; a minimal clinical completion summary is proposed but not yet approved. | Approved contract ownership / exact accepted P03/P04 commit and review references; reconcile logical reference checks versus historical DB-reference expectation; whether any minimum clinical summary is needed. No clinical history/images or public website path into billing. | B09; WP01; T01, T05, T42 |

### Response record (repeat for every scenario and each differing reviewer)

- Worksheet ID / canonical decision ID(s): ______
- Reviewer role / qualification evidence reference / date: ______
- Proposed outcome and exact calculation, wording, role or scope: ______
- Evidence source and applicable edition/effective date: ______
- Rejected alternative(s), reason and limitations: ______
- Dependency evidence / unresolved exception: ______
- Review disposition (OPEN / CHANGES REQUIRED / RECOMMEND FOR OWNER-LED REVIEW): **OPEN**
- Private evidence reference: ______

## 3. Decision reconciliation index (blank, not a second decision register)

Link scenario responses to the **canonical decision register** in the P05 preparation plan. Where responses conflict, document the discrepancy and route it to the relevant qualified reviewers; do not silently select a preferred answer.

| Decision | Required review authority per plan | Response / reconciliation reference | Current state |
|---|---|---|---|
| B01 | Owner + qualified Nepal accounting adviser | | OPEN |
| B02 | Owner + accounting adviser | | OPEN |
| B03 | Clinic operations + owner/accountant; V16 two sources | | OPEN |
| B04 | Owner + clinic/accountant | | OPEN |
| B05 | Owner + accountant | | OPEN |
| B06 | Owner + architect/security + operations | | OPEN |
| B07 | Owner + qualified privacy/accounting adviser | | OPEN |
| B08 | Owner + operational/security reviewer | | OPEN |
| B09 | Architect + owner | | OPEN |
| B10 | Separate explicit owner implementation authorization | | OPEN / HOLD |

## 4. Stop before implementation

This worksheet supplies a traceable intake format for qualified review (including planned human-review scenarios T12, T31, T48 and T52). It does not execute those tests, supply T57 owner acceptance, or authorize P05 WP01–WP10. To proceed, obtain documented decisions for B01–B09 as required by the plan, formal P03/P04 acceptance on exact reconciled baselines and applicable dependency closure, then a separate explicit B10 owner authorization. No assumed VAT/tax, rounding, legal wording, retention rule, financial permission or production settings.

P03 formal acceptance remains 5/8; E06 specialist review, separate authorization and technical verification of WP06-AT-04/full WP06-AT-12 remain mandatory. Preserve V16, V18, OFF-02, OFF-05, OP-02, applicable provider/KMS/restore obligations, P04 decisions and all P06/other clinical and production gates. This worksheet does not change SS-STD-001, ADRs, application source, CI, existing project state or the stage/deployment. No merge or release approval.

## 5. Canonical reference material

- [P05 preparation and acceptance plan (pinned review-only commit)](https://github.com/Shiva721254/janaki-dental/blob/cf1562ff645f5e61d9da1ce53194c704d7f67fd4/docs/P05-PREPARATION-AND-ACCEPTANCE-PLAN.md): sections 2, 5–12.
- [Consolidated owner and specialist decision questionnaires](JDC-OWNER-AND-SPECIALIST-DECISION-QUESTIONNAIRES.md): Parts A, C and D.
- [Post-integration readiness pack](JDC-AG-PARALLEL-004-POST-INTEGRATION-READINESS.md): cross-phase gate and decision ownership.
- [Architecture baseline](ARCHITECTURE.md), [roadmap](ROADMAP.md), [SS-STD-001](engineering/standards/SS-STD-001-master.md).
