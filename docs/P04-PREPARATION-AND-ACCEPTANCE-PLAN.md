# P04 — Clinical management preparation and acceptance plan
**Document:** JDC-P04-PREP-001, revision 0.6 (25 December 2026)  
**Status:** Owner authorized preparation only; architect and specific qualified-review evidence pending; owner-reported D01–D06 confirmations recorded in §14. No P04 implementation or phase acceptance.

## 1. Baseline, scope and release gates

- Source: JDC-ARCH-001 rev 1.0, ADR-01–ADR-12; approved requirements and architecture in the owner source document (physical pages 14, 17, 20, 146–147, 149, 152–156, 160–161, 165–166); repository roadmap; P03 implementation plan; AGENTS.md; SS-STD-001 v1.0 pinned at `5fcd88a646e4b869c2d71b426580175b7aa2eee9`.
- Preparation reference: isolated P03 combined candidate `a9b4d4eb39fa95f3c83b2c27d2ef64377011417f`. This SHA is a planning input, not a declaration of successful final CI, unified integration or P03 acceptance. Reconcile this plan against the exact subsequently approved baseline before branching for implementation.
- P03 formal acceptance remains WP01–WP05 (5/8); E06 partial (AT-04/full AT-12); scoped E07 pass. Do not edit the P03 integration, recovery design or protected branches. No recovery release implementation, key/provider activation, production credentials, real records, deployment, outreach or live pilot.
- P04 covers clinical records, charting, history, corrections and imaging. R10–R13, R20, R23 directly; R6, R15, R17–R19 and R16 operational obligations affect it. No diagnosis automation or clinical recommendations; staff record their own findings.
- Roadmap assigns billing to P05; the older P03 scope separation text lumps Billing with P04 deferrals. Owner confirmed D07 on 25 December 2026: billing remains P05; the older P03 wording does not move it to P04. Prescriptions appear as a P03 deferral but are not explicitly specified in the approved core R10–R13/R20/R23 requirements: excluded per owner-approved D07 pending separate requirements and approval. No SMS, patient portal, lab accounts, stock, SaaS, native apps or translation rollout.
- English first; Western dates first. No additional unapproved product features. Clinical correctness conventions, record-level staff policy and imaging limits must be validated by qualified clinic representatives before implementation. This preparation contains no medical advice or clinical decision rules.

## 2. Traceability and work packages

| WP | Scope and deliverable | Requirements | Dependencies | Acceptance evidence |
|---|---|---|---|---|
| WP01 | Clinical contracts, migration inventory, schema/transaction foundation, minimal module wiring | R6/R10–R13/R15/R20/R23 | Accepted P03 baseline; D01–D06 | Architectural boundary tests, actual PG18 schema/grants, migration parity |
| WP02 | Medical history: allergies, illnesses, medicines, unknown/not asked/none distinction | R23 | WP01; dentist decision D02 | Correct state display and history access tests |
| WP03 | Adult/primary tooth chart and finding history | R10 | WP01; D03 | Valid notation, append-only historical events, keyboard chart |
| WP04 | Visits and staff-entered diagnosis, treatment and notes | R11 | WP01–03 | Visit linkage, draft/final lifecycle, prior visits |
| WP05 | Multi-visit plans and ordered steps; completed treatment summary contract | R12 | WP03–04; Catalogue port | Plan step transitions and cross-module summary only |
| WP06 | Immutable corrections and manual historical paper records | R20/R15/R11 | WP02–05; D04 | Original and correction linked; historical date/provenance; race tests |
| WP07 | Private imaging metadata and provider-neutral synthetic adapter | R13 | WP04; D05 | Correct patient/visit linkage, access/audit, failure compensation |
| WP08 | Clinical offline copy and notes outbox; shared P03 protocol, separate clinical partition | R17/R6/R15 | WP02–06; D01/D06; E06 dependency resolved | Actual staff UI offline, durable reconciliation and separation checks |
| WP09 | End-to-end permission, consent/data minimization and audit review across all clinical surfaces | R6/R15 | WP01–08 | Complete role/record matrix and evidence; no claims of legal compliance |
| WP10 | Full regression, actual browser+PG18+HTTPS+WASM, dentist usability and owner acceptance evidence | all | WP01–09 | Exact SHA CI, dentist review, owner gate |

Work starts only on a separately owner-authorized phase-specific branch from a verified accepted P03 baseline. WP01 precedes all implementation. WP02/WP03 can be isolated after contracts freeze; WP07 can be isolated after visit linkage and imaging decisions; integrate through reviewed composition changes. WP09 security checks run incrementally from WP01, not only at the end. No gated work or real data authorized.

## 3. Architecture and responsibilities

```mermaid
flowchart TD
  Staff[Authorized clinic staff] --> UI[Blazor WASM / Clinic.UI]
  UI --> API[Clinic API / presentation]
  API --> App[Clinical application services]
  App --> Domain[Clinical domain: invariants and lifecycle]
  App --> Repo[Focused clinical repository interfaces]
  Repo --> Infra[Infrastructure adapters]
  Infra --> DB[(PostgreSQL 18 clinical schema)]
  Infra --> Img[Private image storage adapter]
  App --> Contracts[Janaki.Contracts ports]
  Contracts --> Access[Access / audit]
  Contracts --> Patient[Patients summary]
  Contracts --> Appt[Appointments assignment]
  Contracts --> Cat[Catalogue treatments]
  UI --> Offline[Existing encrypted P03 offline core]
  Offline --> API
```

All names below are proposed contract responsibilities, not claims about existing concrete types. Inspect actual P03 interfaces and reuse compatible ones; no duplicated abstractions. Clinical module internal types remain closed; Appointments/Patients/Catalogue/Access access only through contract ports. Runtime composition belongs in API/Infrastructure, not the domain. Clinical may request allowed patient summary, assignment and catalogue reference; no direct queries or cross-schema FK to their tables. Optional appointment-facing plan summary exposes approved minimum treatment label, ordinal and completion state only; no notes, diagnosis or history. Confirm privacy of summary even for reception (D01). Billing integration deferred to P05. Public website cannot call clinical API, read clinical data or access images.
- Presentation: typed request/response DTOs, thin controllers or existing endpoint conventions, focused Blazor components, resource strings, accessible states.
- Application: focused service interfaces for history, chart, visits, plans, corrections, images; policy checks, transactions, DTO mapping, audit. Do not introduce generic CRUD repositories.
- Domain: patient reference, validated tooth identity and dentition, record lifecycle, version and correction invariants, plan step transitions; no DB/UI dependencies.
- Infrastructure: focused repository implementation, PostgreSQL transactions, storage adapter, clock/identity; scoped lifetimes and cancellation tokens. Use existing IClinicTransactionScope, IActivityAuditPort, IPatientSummaryPort, ITreatmentCataloguePort where contract compatibility is confirmed. Assignment check port reuse or explicit change proposal; never bypass Patients/Access policies. Avoid cyclic dependencies.
- API error contract: existing safe validation/problem format, authentication and authorization, CSRF, no-store headers, correlation IDs; invalid requests return safe reason codes, no clinical payload in logs. Denied records must be indistinguishable as required by the existing API policy. Never return another patient's record or authorization details as conflict evidence.

## 4. Data architecture (logical proposal, not SQL or executable migrations)

All identifiers UUID, UTC instants for creation/recording and audit, original historical visit date as a separate calendar date using clinic context Asia/Kathmandu. Store positive BIGINT versions for mutable aggregate concurrency using existing exact string transport at JS boundary; no floating-point substitution. No clinical text in demographics, catalogue, appointment or billing schemas. Internal same-schema composite references enforce patient/visit identity. Provisional limits and retention decisions require clinician/owner approval. No cascade delete of clinical history.

| Table / aggregate | Proposed fields and invariants |
|---|---|
| clinical.medical_history | history_id, patient_id, kind (allergy/illness/medicine), assessment state, author_account_id, observed date, recorded UTC, row_version; distinguish not asked, unknown, none reported, known/reported; presence of known details validated; earlier entries retained |
| clinical.medical_history_revision | revision_id, history_id, prior revision reference, status/detail, author, reason and recorded UTC; append-only; current revision derived without destroying earlier record |
| clinical.visit | visit_id, patient_id, optional appointment_id, dentist account, original visit date, origin (current/paper), status (draft/finalized proposal), recorded UTC, finalized UTC, row_version; validate references via ports; no duplicate identity or cross-patient linkage |
| clinical.note | note_id, visit_id, patient_id, author account, note type (finding/diagnosis/treatment/narrative; not automated), body, status, row_version, recorded UTC; finalized notes immutable; corrections separate |
| clinical.note_correction | correction_id, original_note_id, optional predecessor correction, reason, corrected text, author, recorded UTC; append-only, same patient/visit, explicit ordering; concurrent additions resolve without overwriting |
| clinical.tooth_finding | finding_id, patient_id, visit_id, dentition, tooth code, finding/surface codes (dentist-confirmed), author, recorded/observed date, optional supersedes_id, note reference; append-only events distinguish findings from completed procedures |
| clinical.treatment_plan | plan_id, patient_id, owner dentist, title/summary, lifecycle, version, timestamps |
| clinical.plan_step | step_id, plan_id, ordinal, catalogue_treatment_id optional, visit_id optional, status, completed UTC, row_version; unique order within plan; completion requires appropriate linked visit or explicit clinician-approved workflow |
| clinical.image | image_id, patient_id, visit_id, opaque private object ID, verified media kind, size, content integrity hash, status, uploader, recorded UTC; object address never public; link and status transitions audited |

Do not treat these proposed columns as migrations. WP01 review decides exact aggregate/key names, scopes and reference checks. Current note immutability and revision consistency must be database-enforced with restricted mutation paths and integration tests, not only UI controls. Use explicit constraints, indexes on patient/date/plan/ordered steps, bounded pagination; no cross-schema reads. Runtime role minimum grants; migration role only for DDL. Finalized record deletion or rewriting denied even through normal runtime adapter. Preserve migration numbering from accepted P03, application/test/Compose parity, additive compatibility and existing offline payload support. Image bytes outside database; image metadata not committed as available until private object verified. Staging and retry behavior defined under WP07. Synthetic fixture catalog: Test Patient 001/002, two dentists, assistant, receptionist, administrator, owner; fake adult and primary codes after dental convention confirmation, fictional visits, a three-step fictional treatment plan and generated nonpatient test attachments.

## 5. Permission and audit proposal (V16 remains open)

Do not infer permissions from the role name, UI navigation, or prior patient registry grants. Every operation requires authenticated active account/device, explicit permission and server record-level assignment. Provisional default: Dentist allowed only approved assigned records; Assistant clinical read only is present in the draft architecture but scope is not confirmed, so clinical assistant access remains denied by default until clinic validation; Receptionist/Administrator/Owner no direct clinical detail. Existing admin audit read is not a clinical content permission. Any multi-role union must follow explicitly approved permissions and record restrictions; no owner or administrator implicit override. No standing vendor support account.

| Capability | Dentist assigned | Assistant | Reception | Admin | Owner |
|---|---|---|---|---|---|
| Read history/chart/visits/plan detail | Proposed allow | Deny pending V16 | Deny | Deny | Deny |
| Create/update draft; finalize; add correction | Proposed allow | Deny | Deny | Deny | Deny |
| Record medical history and paper record | Proposed allow | Deny pending who records history | Deny | Deny | Deny |
| Add/read images | Proposed allow | Deny pending V16 | Deny | Deny | Deny |
| Receive clinical offline partition / write offline notes | Proposed allow within approved scope | Deny pending V16 | Deny | Deny | Deny |
| View minimal plan summary | Separate purpose-bound permission; default deny until D01 | Deny | Deny | Deny | Deny |
| View activity metadata | Existing authorized audit policy only; never grant clinical content through audit | | | | |

Record authorization for active patient and current authorized assignment; review semantics of historical patient access after appointment ends, unassigned emergency cases and reassignment (D01); no assumed break-glass feature. Medical history must be visible to authorized dentist before treatment; unknown must never render as no allergy. On each allowed read/write/image retrieval and clinical copy retrieval, audited actor, action, resource ID, time, outcome and minimal request metadata; rejected high-risk actions recorded safely according to existing audit policy. No clinical text, patient names, binary content, raw tokens or keys in audit/logs. Audit failure on clinical workflow fails closed; business write/sync/audit must be atomic, using current P03 transaction boundary. Record offline author separately from authenticated transmitting identity, do not claim offline user proof equals online authentication.

## 6. API and application contracts (proposal; no implemented endpoints)

All relative to /api/v1/clinical. Access policy applies to every route and subordinate resource; safe paging with bounded page sizes; validate patient/visit relationship server-side, irrespective of supplied IDs. IDs and row-versions use current P03 contract conventions. Write responses are repeatable/versioned; stale writes return controlled conflict; do not expose unauthorized data in any error. Final names to be reconciled with existing endpoint conventions in WP01.

| Method + route | Purpose | Version/lifecycle |
|---|---|---|
| GET /patients/{patientId}/history | History summary with allergies/illnesses/medications and recorded state | audited; no-store |
| PUT /patients/{patientId}/history/{entryId} | Record/update history via immutable revision path | operation ID + expected revision |
| GET /patients/{patientId}/chart | Tooth chart with history references | audited; paging for detailed history |
| POST /patients/{patientId}/chart/findings | Add finding/event | immutable ID; supersession checked |
| GET /patients/{patientId}/visits | Visit list, prior notes on explicit detail access | cursor/paging |
| PUT /patients/{patientId}/visits/{visitId} | Create or revise visit draft including paper origin | CAS, stable original date |
| GET /visits/{visitId} | Visit, relevant history and authorized note details | audited |
| PUT /visits/{visitId}/notes/{noteId} | Save editable draft note | CAS, finalized denial |
| POST /visits/{visitId}/finalize | Finalize visit and qualifying notes | atomic lifecycle + version |
| POST /notes/{noteId}/corrections | Append linked correction with reason | immutable ID, expected lineage |
| GET /patients/{patientId}/plans | List and view plans | record access |
| PUT /patients/{patientId}/plans/{planId} | Create/update plan draft | CAS |
| PUT /plans/{planId}/steps/{stepId} | Add/transition or link step to visit | CAS; validated ordering and treatment reference |
| POST /visits/{visitId}/images | Authorized synthetic attachment ingestion | idempotent metadata/object lifecycle |
| GET /visits/{visitId}/images | Authorized metadata list | no raw storage URI |
| GET /images/{imageId}/content | Authorized and audited private retrieval | no-store; object unavailable safe failure |

Use existing authenticated offline-copy/sync operations and verification keys. Extend only after P03 acceptance and E06 review; no separate unencrypted clinical index, API cache or parallel sync protocol. Version compatibility, explicit operation types for clinical note drafts and approved chart/history actions; offline capabilities beyond visit notes require D06, not assumed. No automatic patient creation in Clinical. Preserve previous role policies and P03 existing tests. Required clinically meaningful conflict response: show authorized current and proposed values, reason and explicit reapply/correction action; no automatic merging clinical text or silently dismissing conflict.

## 7. Offline and image workflow

### Offline
Inherited architecture has seven-day role-filtered encrypted cache, separate role key partitions, 10-minute idle lock and 24-hour default hard unlock (V18 still open), cross-tab lock, visible pending/conflict states and immutable operation IDs. Retain the existing implemented P03 safety behavior and prove it with new clinical data shapes. Clinical copy only includes authorized near-term patient records in approved minimum scope, not full older archive and never old image bytes; verify with actual response, IndexedDB and UI evidence. Reception receives neither clinical fields nor keys. Use existing account/device/partition isolation, authenticated receipts and version semantics, audit plus durable outbox. Passive views never extend idle credentials. Clear decrypted content on lock, failed login/switch and revocation when known; show stale/offline label. Do not promise revocation while completely disconnected or browser storage persistence. When no eligible cached record, explicitly require internet, never show stale information as current.
- Draft visit note is the minimum proposed offline write (R17); finalizing notes, corrections, chart and history writes offline are prohibited by default until dentist and architecture review D06. No image upload or archived image retrieval while offline. No real recovery release, enrollment or provider implementation; keep E06 open until separate resolution. Existing pending ciphertext preserved on lock/expiry; loss/eviction must be explicitly indicated. No invented receipts, silent drops or marks accepted. Lost response resumes same authorized operation and server decides once.
- On reconnect verify live permissions/device before replay, expected version, canonical payload and signed receipt binding. Distinguish stale draft vs final record; never overwrite finalized note. Conflict retains both authorized versions, visible resolution; preserve failed or unauthorized operations sealed pending approved reconciliation. Simulated failures cannot be claimed as actual recovery or OS durability.
- E06, installed PWA OFF-02, OS reboot OFF-05, V18 and production key/backup obligations remain explicitly open until separate evidence. P04 cannot waive these.

### Imaging
Use a focused clinical image service and a private storage adapter with a synthetic local/test implementation only after coding approval. No provider activation. Dentist confirms image formats (e.g. accepted standard formats or DICOM scope; no assumption), file caps, photo use and import workflows. Validate authorized patient and visit before accepting input; restrict size/types and content verification, safe filenames/metadata, avoid unneeded metadata, reject invalid input; no public URL, no service-worker storage, no raw paths in UI/logs. Do not alter diagnostic image pixels without clinician approval. Use private temporary staging; verify object integrity and finalize metadata plus audit; on failure leave no available record, handle staging expiry/cleanup and retries safely with durable state and explicit synthetic tests. Retrieval checks current policy and linked record before serving bytes; audit allowed retrieval, no-store, safe content disposition. No object access through public website. Provider security, performance, retention and independent backup/restore remain gates; do not claim clinical imaging workflow production-ready.

## 8. Proposed screens and human review

- Patient clinical workspace: patient identity and visit context always visible; history warning/status, chart, visits, plan, imaging tabs; permission-gated routes and no clinical links for unauthorized staff. Current display of history status must distinguish unknown/not asked/none; avoid color-only states.
- Tooth chart: adult/primary selector, accessible tooth labels and keyboard controls, chronological list alternative; dentist chooses convention and approved surface/finding vocabulary. Preserve previously recorded findings even when status changes.
- Visit: prior notes and history accessible before recording; draft/save/finalize with explicit finality confirmation, separate correction timeline, paper original date and provenance. No diagnostic recommendations.
- Treatment plan: ordered steps and link to performed visits; show completed/remaining steps; only minimum appointment-facing summary if authorized.
- Images: correct patient and visit visible, online-required state, upload progress/error, authorized viewing.
- Offline: read-only/limited-write label, last valid copy, pending/conflict count scoped to current session, clear authentication/expiry/eviction behavior; keyboard and screen-reader status.
- English resource strings; clinic timezone and original date separately; accessible semantic inputs, focus, contrast, zoom/mobile and status messages. Do not claim WCAG conformance without appropriate review.

## 9. Acceptance test catalogue — planned, not executed

A test is satisfied only with explicit expected and actual outcomes, exact SHA, environment, role, synthetic fixture and artifacts. No skips for required live cases. Listed scenarios are minimum requirements; expand parameterized role and data sets. Unit = U; real PostgreSQL18+API = I; browser real HTTPS/WASM/PG18 = B; architecture/migration = A; human dentist/owner = H.

| ID | WP | Type | Scenario / expected outcome |
|---|---|---|---|
| T01 | 01 | A | Six closed module boundaries; direct cross-schema or module-internal dependency absent. |
| T02 | 01 | A | Clinical migration inventory exact across application, test and Compose; repeatable. |
| T03 | 01 | I | Runtime role cannot DDL, delete immutable history, or modify other schema outside existing ports. |
| T04 | 01 | I | Valid patient/visit relationship stored; wrong/missing patient or mismatched visit refused without orphan. |
| T05 | 01 | I | Business write plus audit rollback on injected transaction failure. |
| T06 | 01 | U | Valid and invalid versions; stale version and precision handling at JS boundary. |
| T07 | 02 | U | Not asked, unknown, none reported, known represented separately. |
| T08 | 02 | I | Known history stored and retrieved for correct assigned patient; revision history retained. |
| T09 | 02 | B | Allergy visible before visit editing; no-known versus not-asked clearly differentiated. |
| T10 | 02 | I | Invalid status/detail combinations refused; stale change cannot overwrite current revision. |
| T11 | 02 | I | Unassigned or disallowed actor cannot read/write history. |
| T12 | 02 | H | Qualified dentist confirms terminology, question workflow and required alerts. |
| T13 | 03 | U | Approved adult and primary notation validated; invalid or mismatched tooth codes refused. |
| T14 | 03 | I | Finding saved on correct tooth/patient/visit; subsequent finding preserves earlier event. |
| T15 | 03 | I | Wrong-patient finding reference and invalid supersession rejected. |
| T16 | 03 | B | Adult/primary navigation and tooth event history work with actual UI. |
| T17 | 03 | B | Keyboard selection, accessible names and non-color indication. |
| T18 | 03 | H | Dentist confirms notation, surface/finding vocabulary, chart semantics. |
| T19 | 04 | I | Draft visit/notes created and stored against valid patient/authorized dentist. |
| T20 | 04 | B | Previous authorized visit visible; wrong patient's visit not shown. |
| T21 | 04 | I | Finalize valid visit with audit, reject inconsistent/invalid transition. |
| T22 | 04 | I | Concurrent draft changes: one current version wins, stale editor sees conflict. |
| T23 | 04 | I | Finalized note cannot be overwritten/deleted via runtime adapter or normal API. |
| T24 | 04 | B | Finalization confirmation and distinct read-only status after refresh. |
| T25 | 05 | U | Ordered plan step state/transition rules reject invalid or duplicate ordering. |
| T26 | 05 | I | Three-step synthetic plan shows correct completed/remaining count. |
| T27 | 05 | I | Wrong-patient visit, inactive catalogue selection where prohibited, invalid step state rejected. |
| T28 | 05 | I | Only approved minimal summary contract leaves Clinical, no notes/history. |
| T29 | 05 | B | Plan and linked visit progress persist across refresh and authorized sign-in. |
| T30 | 06 | I | Append correction with original/reason/actor/time and original unchanged. |
| T31 | 06 | I | Concurrent corrections retain history and enforce agreed predecessor rules. |
| T32 | 06 | I | Runtime cannot alter/delete finalized note/correction; denied attempts safe. |
| T33 | 06 | B | Historical paper visit original date visible; entry timestamp and From paper provenance distinct. |
| T34 | 06 | I | Invalid historical date or cross-patient correction rejected; no fake original author. |
| T35 | 06 | H | Dentist approves correction/finalization and paper transcription workflow. |
| T36 | 07 | I | Synthetic allowed attachment available only for correct authorized patient+visit. |
| T37 | 07 | I | Invalid size/type/content rejected; no available metadata or public object URI. |
| T38 | 07 | I | Interrupted upload/metadata/audit failure leaves no falsely available image; retry safe and staged cleanup tracked. |
| T39 | 07 | I | Image retrieval permission rechecked; disallowed actor denied; no-store headers and audit checked. |
| T40 | 07 | B | Image opens only from correct visit and authorized identity; offline explicit unavailable. |
| T41 | 07 | H | Dentist confirms attachment format, quality and acceptable viewer behavior. |
| T42 | 08 | I | Clinical offline copy restricted to assigned eligible seven-day records; no image binaries. |
| T43 | 08 | B | Reception account never receives clinical payload/key and cannot display clinical copy. |
| T44 | 08 | B | Assigned dentist enters fictional note through actual staff UI during actual connection outage, persisted encrypted. |
| T45 | 08 | B | Reconnection/lost response retries once; verified receipt and server durable business/audit evidence. |
| T46 | 08 | B | Stale remote version or finalized note refuses offline reapply; visible conflict retains data. |
| T47 | 08 | B | Account switch or failed authentication clears prior decrypted UI; no cross-account read or count. |
| T48 | 08 | B | Cross-tab manual/idle lock clears clinical state; passive view does not extend idle. |
| T49 | 08 | B | Expired unlock or seven-day cache blocks writes; pending encrypted outbox retained. |
| T50 | 08 | B | Storage eviction/partial cache loss indicated accurately; no claim of restored data without evidence. |
| T51 | 08 | I | Current revoked/blocked session denied sync/replay before receipt lookup. |
| T52 | 08 | I | Duplicate operation with altered payload denied; atomic business/sync/audit rollback. |
| T53 | 08 | B | Forged/mismatched receipt cannot mark clinical operation accepted. |
| T54 | 08 | B | Application update preserves valid pending operations, incompatible record explicitly held. |
| T55 | 09 | I | Every clinical route × all five role classes × assigned/unassigned records; allowed and denied expectations. |
| T56 | 09 | I | No clinical access through website, registry, catalogue, scheduling or audit metadata. |
| T57 | 09 | I | API auth, CSRF, record authorization and no-store for all clinical routes. |
| T58 | 09 | I | Clinical read/write/image/copy activity audited with metadata only; no sensitive logs. |
| T59 | 09 | B | Logout/policy changes and account switching: no prior clinical DOM/local cache exposure. |
| T60 | 09 | I | Loss of audit/persistence adapter fails closed with no unauthorized partial success. |
| T61 | 10 | A | Existing P00–P03 fixtures/gates unchanged and full CI succeeds at exact candidate SHA. |
| T62 | 10 | A | C#/JS syntax-aware 10-line limit, format/build warnings, architecture and clinical coverage gate pass. |
| T63 | 10 | I | Required live real PG18, HTTPS, WASM and browsers; no skipped gate; retain P03 actual E2E. |
| T64 | 10 | B | Keyboard/mobile/200% zoom, automated accessibility and actual screen-reader observations. |
| T65 | 10 | H | Dentist sign-off of synthetic adult/primary chart, history, note, plan, correction, image and offline workflow. |
| T66 | 10 | H | Owner reviews evidence, residual limits and scope; separate explicit acceptance; no deployment implication. |
| T67 | 10 | I | Synthetic image metadata/bytes and clinical history included in future restore inventory; verify using isolated synthetic restoration or record open P05/P07 dependency. |
| T68 | 10 | A | Dependencies/Gitleaks/CI runtime policy, Docker/Compose and migration parity pass without exclusions/gate bypasses. |

Coverage of permission matrix: parameterize each route by each role and record condition, not just one test per route. Add negative multi-role, locked/invalid device, missing consent/assignment where applicable; privacy checks cover derived summaries, caches and audit not just direct API. Additional E06 recovery tests remain governed by separate design and approval—not a release path to be implemented in P04 preparation.

## 10. SS-STD-001 quality gates and evidence format

- Preserve all existing P03 quality gates and exact tested floors; P04 adds meaningful Clinical business/application line coverage >=80% with documented exclusions, not aggregate coverage hiding uncovered authorization. Confirm baseline actual counts after P03 acceptance; 413 .NET and 47 offline tests + 1 live E2E are reported prior candidate evidence, not this draft's run. No fabricated results.
- Every handwritten method/function/constructor/accessor/local function/test <=10 physical implementation lines per pinned rule, no statement packing; syntax-aware Roslyn/JS checks; format, Release build zero warnings/errors; focused services/repositories via interfaces, explicit DTOs, constructor injection, no IQueryable leakage.
- Real PostgreSQL18 constraints/transactions, migrations parity, test isolation, full mandatory actual browser/API/PG18/WASM/HTTPS integration (fail if unavailable, not skipped), accessibility manual and automated; npm/NuGet dependency/security checks, Gitleaks, reviewed immutable action pins, Docker/Compose; no workflow threshold changes or bypass.
- Evidence per test: ID, WP, exact SHA, command/environment/browser versions, expected/actual, pass/fail/blocked, evidence path, date, reviewer, limitation. Synthetic fixtures only, no medical details from actual patients. Separate owner-reported manual evidence from independently verified results and record exact provenance.
- WP completion: reviewed implementation, green targeted tests and all required CI, explicitly recorded open obligations, no unmet mandatory acceptance test; separate formal P04 acceptance by owner after dentist review. No automatic merge/deploy.

## 11. Decision register — blocking before respective implementation

| Decision | Owner/qualified reviewer | Recommendation and open question | Gate |
|---|---|---|---|
| D01 | Owner + clinic dentist/operations | Confirm V16: who can read/write all clinical actions; how assignment, historical access and assistant read work; minimal treatment summary for reception. Default deny unknown privileges. | WP01 policy; WP09 |
| D02 | Dentist/clinic | Confirm medical-history recorder, state vocabulary and display; what minimum fields are necessary. | WP02 |
| D03 | Dentist | Confirm chart notation for adult/primary teeth, surfaces, finding/procedure codes and chart correction semantics. | WP03 |
| D04 | Dentist + owner | Confirm draft/finalization rules, correction lineage and paper provenance/date, no deletion of finalized notes, approved retention approach. | WP04/06 |
| D05 | Dentist + owner | Confirm X-ray/photo formats, sizes, diagnostic fidelity, authorized retrieval/retention. Synthetic adapter only; managed provider obligations separate. | WP07 |
| D06 | Owner + architect/security reviewer + dentist | Confirm P04 offline scope (minimum authorized visit-note draft, no old images); E06 resolution prerequisite and V18/OFF-02/OFF-05 obligations; no recovery provider/release authorization. | WP08 |
| D07 | Owner/architect | **Owner-approved (25 December 2026):** billing remains P05; prescriptions excluded pending separate approval. | D07 closed; respect scope in all packages |
| D08 | Owner | Confirm approved exact P03 baseline, formal P03 status, independent architect review, and explicit P04 implementation authorization after decisions. | Before any P04 code |

Do not ask owner to settle clinical decisions alone; dentist input is necessary. No contact or fieldwork authorized by this preparation. No legal sufficiency conclusion. Retained V16, V18, OP-02, OFF-02, OFF-05, production key/KMS/backup and password-screening obligations are not closed by this report. If any gate is blocked, record it; do not bypass by narrowing an accepted requirement without owner/architect review.

## 12. Handover and readiness checklist

- [x] Requirements traced to ten proposed work packages.
- [x] Proposed schema, service/repository/API boundaries and UI workflows documented.
- [x] Conservative permission and offline proposals documented with unresolved decisions.
- [x] 68 planned acceptance scenarios plus mandatory parameterized coverage.
- [x] SS-STD-001 and existing CI preservation specified.
- [ ] Independent architect review of this preparation.
- [x] D07 owner scope confirmation recorded (25 December 2026).
- [x] Owner-reported D01–D06 confirmations captured (submitted 25 December 2026; reported review date 26 November 2026).
- [ ] Verify review scope/date, reviewer qualifications/functions and decision-specific outcomes for D01–D06 (see §14; no outreach implied).
- [ ] Final P03 integration and formal acceptance; E06 resolved or explicitly approved architecture decision without gate weakening.
- [ ] Rebase/reconcile planning against final accepted baseline and existing source contracts.
- [ ] D08 explicit owner authorization of P04 implementation.

No application source, migration, test implementation, workflow, provider or release change is part of this document. Preparation only. No changes to PROJECT_STATE on active integration branch. The subsequent implementation plan must be reviewed and finalized as a separate gate.

## 13. Consolidated qualified clinical and architecture review checklist

**Review status:** Owner reports D01–D06 confirmed, with reported review date 26 November 2026 and outcome 'great' for each. Decision-specific evidence remains pending assessment/clarification as detailed in §14. D07 is confirmed by owner. D08 is not authorized. This question sheet plus the owner's report is not independent proof of qualified clinical review. No outreach, clinical workflow observation, recordings, real patient data, or implementation is authorized. Use fictional cases only and collect non-identifying outcomes. Record disagreements, constraints, or conditions explicitly; do not infer acceptance from silence.

### D01 — Clinical permissions and assignment (V16)
**Review participants:** qualified dentist, clinic operations representative, owner; architect/security reviewer reconciles the decision with existing assignment and audit policies.
- For each capability (read history, read chart/visit, create/edit draft, finalize, correct, record paper history, image read/write, clinical offline access), confirm allowed roles and denied roles.
- Should assistant access be read-only for a particular assigned patient, or remain denied? Confirm what assistant can see and whether there is an operational reason for any additional capability.
- Specify which assignment establishes access, when access starts/ends, how prior visits are accessed, and what happens after reassignment. Is any exceptional access necessary? Do not assume emergency override.
- Can reception see a minimal treatment-plan summary; if so, which exact fields and for what purpose? No diagnosis, note or medical-history information in reception datasets.
- Confirm what admin/owner may see in audit metadata without gaining clinical content, and multi-role policy. Record allowed/denied expectations for each role and record condition.
- Evidence: a non-identifying role/capability/record-condition matrix, reason for any extra grant, reviewer role/date, and unresolved V16 matters. Default deny disputed or unspecified grants.
- **Outcome:** [ ] confirmed [ ] conditional [ ] changes needed [ ] pending. Summary: ______

### D02 — Medical history
**Review participant:** qualified dentist.
- Who records and updates medical history; which fields are essential for allergies, illnesses and medicines?
- Which terms accurately distinguish not asked, unknown, none reported, and known/reported? Confirm whether additional states are necessary.
- How should current history be presented before a visit and how should uncertainty be indicated without inventing a medical warning or recommendation?
- Confirm who can correct a history entry, how changes should be visible, and whether prior revisions need explanation.
- Evidence: approved field/state vocabulary, fictional examples and presentation constraints; any required alerts described by dentist, not generated as clinical advice.
- **Outcome:** [ ] confirmed [ ] conditional [ ] changes needed [ ] pending. Summary: ______

### D03 — Adult and primary tooth chart
**Review participant:** qualified dentist.
- Which tooth notation and labeling system should be used? Confirm adult/primary chart organization and mixed-dentition needs within approved R10. Confirm exact terminology and valid surface/finding/procedure codes.
- What is the distinction between an observed finding and a recorded completed treatment? What does a later update mean for the previous chart event?
- Confirm tooth history, correction semantics, absent/unknown tooth handling, and keyboard-accessible alternatives to visual tooth selection.
- Evidence: clinician-approved example notation and fictional chart cases covering adult, primary, historical event and correction; any scope expansion isolated for separate owner approval.
- **Outcome:** [ ] confirmed [ ] conditional [ ] changes needed [ ] pending. Summary: ______

### D04 — Visit and note lifecycle, corrections, paper provenance
**Review participants:** qualified dentist and owner.
- Confirm what makes a visit/note a draft versus finalized, who may finalize, and whether a visit can be finalized while required notes remain incomplete.
- Confirm correction author, reason, date and linkage; original finalized notes are retained and cannot be overwritten/deleted in the normal workflow. Explain any clinical need for a different correction presentation, without silently changing that invariant.
- For historical paper entries, record original date separately from actual transcription date/author, and mark as from paper; determine how unknown or uncertain original date is represented.
- Confirm record retention requirements and escalation to qualified privacy/legal review if needed; no unreviewed purge or retention deadline.
- Evidence: state diagram or written lifecycle, fictional finalized/corrected example, paper-source example, retention constraints and unresolved matters.
- **Outcome:** [ ] confirmed [ ] conditional [ ] changes needed [ ] pending. Summary: ______

### D05 — Clinical image records
**Review participants:** qualified dentist, owner, architect where needed.
- Confirm required X-ray and photo formats, whether DICOM is actually necessary in v1, acceptable file/size limits, image integrity and viewing requirements. Preserve originals; no diagnostic pixel changes without explicit approval.
- Which staff may attach, view and correct attachment metadata? Confirm patient/visit linkage and handling of incorrectly associated images without automatic destruction.
- Confirm whether preview/thumbnail is needed and what is permissible to store; old image bytes remain unavailable offline.
- Confirm retention and backup expectations, and what a failed upload or unavailable image must communicate. Only synthetic/provider-neutral preparation or test adapter after implementation authorization; no real provider selected or activated here.
- Evidence: format/size policy, viewing and privacy constraints, and pending OP-02/provider matters. No real clinical images collected.
- **Outcome:** [ ] confirmed [ ] conditional [ ] changes needed [ ] pending. Summary: ______

### D06 — Clinical offline boundaries
**Review participants:** qualified dentist, owner, architect/security reviewer.
- Confirm minimum eligible offline dataset for assigned patients and whether authorized **draft visit-note entry** is sufficient for R17; otherwise document required additions for separate architecture/security review. Finalizing/corrections and other clinical writes offline remain denied unless expressly agreed and proven.
- Confirm no old image bytes offline, how users recognize stale records, pending state, conflict, expiration, or unavailable history, and acceptable online-only actions.
- Confirm who can transmit another author's queued change under approved identity/permission policy; do not expand beyond established P03 rules by implication. Keep authorship distinct from authenticated transmitting identity.
- Require explicit E06/AT-04/full AT-12 resolution before enabling dependent recovery functionality; V18, OFF-02, OFF-05 and production key/backup obligations remain open until actual evidence. No recovery release/provider activation is authorized.
- Evidence: offline capability/role matrix, synthetic workflow acceptance criteria, residual risks and dependencies (not claims that the devices or recovery provider have been tested).
- **Outcome:** [ ] confirmed [ ] conditional [ ] changes needed [ ] pending. Summary: ______

### D07 — Owner scope confirmation (closed)
- Owner confirmed on 25 December 2026: **billing and payments belong to P05; prescriptions remain excluded from P04 pending separate approval.**
- This decision resolves the planning interpretation of the earlier P03 deferral wording without changing any accepted source requirement, P03 implementation, or ADR.
- It does not grant authority for P04 coding, production, E06 release, provider activation, or other scope changes.

### D08 — Separate implementation entry gate (not requested yet)
Require the owner-reviewed exact P03 accepted baseline and CI provenance; documented E06 disposition without bypassing existing gates; D01–D06 qualified review outcomes; independent architecture review and reconciled P04 plan; explicit P04 implementation authorization. All conditions must be evidenced before coding begins. Gate remains closed.

### Review submission format
Submit the eight decision identifiers with a non-identifying status and short outcome. For D01–D06, include reviewer qualification/function (not identity), review date, constraints and requested changes. D07 can be carried forward as already confirmed. D08 remains pending until prerequisites. A conditional result does not equal approval and shall identify responsible reviewer and next action.

| Decision | Status | Reviewer function/date | Non-identifying outcome and conditions |
|---|---|---|---|
| D01 | Owner-reported confirmed; evidence pending | surgeon / 2026-11-26 | great |
| D02 | Owner-reported confirmed; evidence pending | doctor / 2026-11-26 | great |
| D03 | Owner-reported confirmed; evidence pending | doctor / 2026-11-26 | great |
| D04 | Owner-reported confirmed; evidence pending | doctor / 2026-11-26 | great |
| D05 | Owner-reported confirmed; evidence pending | doctor / 2026-11-26 | great |
| D06 | Owner-reported confirmed; evidence pending | doctor / 2026-11-26 | great |
| D07 | Confirmed | Owner / 2026-12-25 | Billing P05; prescriptions excluded pending separate approval |
| D08 | Pending | — | No P04 implementation authorization |

The consolidated review sheet completes the presently authorized documentation preparation. It cannot replace independent qualified review or final phase authorization.

## 14. Bulk owner-reported review outcomes and evidence assessment

**Record date:** 25 December 2026. **Reported review date:** 26 November 2026, preserved exactly as supplied. The following entries are owner-reported, not independently verified clinical or architectural sign-off. No reviewer identity, patient data or other sensitive material was provided or requested.

| Decision | Reported status | Reported reviewer function | Reported date | Verbatim outcome | Evidence disposition |
|---|---|---|---|---|---|
| D01 | Confirmed | surgeon | 2026-11-26 | great | Specific clinical/operational role and assignment matrix not evidenced; surgeon's dental qualification and operations/owner confirmation not established |
| D02 | Confirmed | doctor | 2026-11-26 | great | Specific dental qualification, minimum history fields, state vocabulary, write/correction roles and presentation not evidenced |
| D03 | Confirmed | doctor | 2026-11-26 | great | Specific dental qualification, adult/primary notation, surface/finding/procedure vocabularies and correction semantics not evidenced |
| D04 | Confirmed | doctor | 2026-11-26 | great | Specific dental qualification, draft/final lifecycle, correction lineage, historical date/provenance and retention/owner resolution not evidenced |
| D05 | Confirmed | doctor | 2026-11-26 | great | Specific dental qualification, allowed formats/limits, image fidelity/access/retention and owner/provider constraints not evidenced |
| D06 | Confirmed | doctor | 2026-11-26 | great | Specific clinical scope and architect/security/owner concurrence on offline capability boundaries and recovery dependencies not evidenced |

**Completeness assessment:** Six of six requested review reports received; six of six reported confirmed; zero of six have sufficient decision-specific evidence to establish the respective implementation gates from the supplied statements alone. D07 remains separately owner-confirmed; D08 remains closed. The reported date precedes the 22 December 2026 approved requirements/architecture baseline and the 25 December 2026 review checklist. It may represent a valid earlier discussion, or a date error; do not silently change it or infer that the latest specific plan was reviewed. Clarify what version/scope was reviewed and whether the date is accurate. Surgeon/doctor alone does not establish a dental qualification or the necessary operations/architecture/security review functions. Do not infer identity or disqualify an appropriately qualified person solely from their short reported role.

**Disposition and next evidence (one consolidated owner clarification, no outreach):**
1. Confirm or correct the supplied date, identify whether this was an earlier general clinical discussion or an actual review of the current specifically described decisions, and specify reviewer qualification/function without identifying anyone.
2. Submit short non-identifying outcomes for D01–D06: concrete allowed and denied roles/assignment conditions; agreed history fields/states; adult/primary chart notation/codes; finalization/correction/paper-date rules; image formats and limits; offline allowed operations/data and online-only exclusions. Include conditions or explicitly mark unreviewed elements; do not invent facts to complete the checklist.
3. Record which decisions needing owner, clinic operations, or independent architecture/security review have actually been confirmed by those functions. Maintain V16/V18/OP-02/OFF-02/OFF-05 and E06/AT-04/full AT-12 as open unless separately supported with required evidence.
4. Retain the conservative proposed boundaries, unmodified 68 planned acceptance scenarios, and all SS-STD-001 gates. Unknown permissions remain denied; do not convert the general outcome into clinician-approved notation, clinical policy, real image limits, or recovery authority.
5. The currently authorized work is documentation-only. No application source changes, real patient data, outreach, fieldwork, provider/recovery activation, gated tests/implementation, deployment, P03 acceptance or protected-branch merge. Reconcile against final accepted P03 SHA and obtain separate owner implementation authority under D08 only after the actual prerequisite outcomes are established.

**Status summary:** 7/8 decisions reported confirmed (D01–D07), 1/8 decision closed on adequate supplied evidence (D07 scope only), 6 need decision-specific clarification and D08 is not authorized. No new clinical or technical gate is closed by the owner-reported general confirmations.

## 15. Owner clarification of earlier dental discussion

**Recorded:** 25 December 2026 (owner report). **Confirmed reported discussion date:** 26 November 2026; no correction requested. **Scope:** earlier general discussion, not a review of the detailed December P04 plan. **Reviewer qualification:** owner reports qualified dentists/dental surgeons (selected "dentists"). **Additional verbatim outcome:** "agreed".

Assessment: This resolves the date/scope ambiguity and supplies owner-reported dental qualification; it does not independently verify qualifications or show which specific December decisions were agreed. Earlier clinical input is useful background and positive evidence of preliminary consultation. No D01–D06 specific gate is closed; neither D07 nor D08 changes. No evidence is supplied for clinical operations, owner, architect/security co-review or a current P04 acceptance review. Original reports in §14 remain unchanged for provenance; this supplement supersedes its unanswered date/scope/qualification questions only.

Remaining work before D08: review the actual current proposed D01–D06 clinical decision checklist with the appropriate qualified functions when the owner arranges that review; record concrete outcomes or explicitly unresolved matters. Retain all conservative permissions, clinical design constraints, 68 planned acceptance scenarios, P03/E06 and SS-STD-001 gates. No outreach, fieldwork, implementation, provider or release authorization. No additional generic questions are required now; the blocker is decision-specific evidence, not another repetition of the same general confirmation.

## 16. Source-linked architecture consistency review (preparation only)

**Review date:** 25 December 2026. **Exact read-only reference:** `a9b4d4eb39fa95f3c83b2c27d2ef64377011417f`. Reviewed targeted contract files in `src/Janaki.Contracts/`: P03ModuleContracts.cs, PatientManagementContracts.cs, AppointmentContracts.cs, AccessContracts.cs, ClinicTransactionContracts.cs, PlatformContracts.cs, OfflineCopyContracts.cs, SyncMutationContracts.cs, SyncFingerprintContracts.cs, SyncOperationLogContracts.cs, SyncReceiptContracts.cs; and `src/Janaki.Modules.Clinical/Janaki.Modules.Clinical.csproj`, `deploy/check-coverage-gate.py`, `.github/workflows/ci.yml`. These are exact-reference observations of definitions and workflow configuration, not executed tests or verification of final P03 integration. This is a preparatory self-review, not the independent architect sign-off required by D08. Recheck against the eventual accepted P03 SHA before implementation.

| Ref | Existing interface or gate observed | P04 preparation finding and recommended disposition |
|---|---|---|
| AR01 | Clinical project already targets net10.0 and references Janaki.Contracts, not other modules | Extend the existing closed Clinical project rather than creating duplicate module, service project or direct dependency. Confirm composition and migration registration at WP01. |
| AR02 | IPatientSummaryPort.FindAsync(actorAccountId, patientId, ct) and separate FindForBookingAsync | Use purpose-appropriate patient summary and current record authorization; do not use booking-specific access as a clinical permission. Reconcile inactive/historical patient semantics in D01. |
| AR03 | IPatientAssignmentPort.GetAssignedPatientIdsAsync(dentistAccountId, ct) and repository overload with utcNow | Existing assignment boundary is available. Reuse rather than duplicate. It provides assigned IDs, not evidence that historical access, assistant scope, ongoing treatment or exceptional access are authorized. D01 remains open; do not call assignment repository directly from Clinical. |
| AR04 | IAppointmentManagementPort.GetAsync(actorAccountId, appointmentId, ct) yields authorized appointment DTO with patient ID; ITreatmentCataloguePort has ordinary and booking-specific lookup | Verify linked visit and patient using approved contract semantics. Preserve historical treatment references despite deactivation and prohibit unintended scheduling/billing mutation from clinical services. Do not equate catalogue prices with current clinical charge. |
| AR05 | ClinicPermissions already defines clinical.read/clinical.write; IAuthorizationPort exposes role permission resolution | Existing permission constants are not proof of approved Clinical endpoint policy. Combine live authenticated account/device, relevant permission and record assignment. Require explicit decision on draft/final/correction/image and assistant granularity; fail closed where D01 unresolved. |
| AR06 | IClinicTransactionScope.ExecuteAsync accepts asynchronous callback; contract explicitly forbids nesting or parallel callbacks and RequireActive fails closed by default | Compose business mutation and audit inside one sequential transaction; avoid nested transaction owners between outer sync and inner Clinical service. Separate normal API orchestration from the transaction-aware mutation participant without duplicating domain rules. |
| AR07 | ActivityAuditEntry includes actor and transmitting account fields; IActivityAuditPort.RecordAsync signature exposes actor but not transmitter | For offline audit use the pre-existing verified sync audit orchestration or a reviewed compatible contract; do not pretend RecordAsync accepts a transmitter. WP01/08 must demonstrate truthful author/transmitter attribution and no health data in logs. |
| AR08 | OfflineCopyDto is P03-only: patient, appointment and treatment lists, auth window, receipt keys; OfflineCopyPolicy defines 7 days, 1000 records and 24 hours | Add only explicitly approved clinical copy projection via a compatible boundary and separately authorized clinical partition. Do not append clinical records to the existing reception-facing DTO by default. Keep old client compatibility, apply bounded limits before materialization, and reject oversize safely without data leakage. |
| AR09 | OfflineMutation supports patient/create/update/deactivate and appointment/create/reschedule/status only; ISyncMutationParticipant.PrepareAsync produces canonical typed mutation | Clinical draft-note operation requires explicitly versioned typed participant after approval. Reuse existing fingerprints, operation-log, receipt and transaction path; no parallel sync protocol. Role/device/record authorization and canonical preparation must precede replay, with no unauthorized receipt or conflict detail. |
| AR10 | SyncReceiptContent binds operation, actor, device, outcome and nullable long row version; SyncOperationBinding stores payload hash | Maintain existing receipt protocol and exact version handling through browser interop. Verify association with sealed active-session clinical outbox; do not change signed receipt schema without separate compatibility approval. Keep cross-author transmission policy closed pending D06. No recovery-provider/release code. |
| AR11 | Coverage script TARGET_PACKAGES includes Access, Patients, Catalogue, Appointments only; each target is fail-closed when coverage data missing; threshold 80% | After P04 implementation authorization, extend gate to Clinical while preserving every existing target/floor and missing-data behavior. Do not configure this now. Validate exclusions separately; coverage metrics do not replace route/record authorization tests. |
| AR12 | CI workflow includes required offline gate, migration parity and live WP08 PG18/HTTPS/WASM gate; push triggers develop and feature/** | Preserve actual P03 live gate. P04 needs explicit mandatory clinical live acceptance (not optional smoke or skipped suite). Add gate only during approved implementation, retain migration parity and immutable action/runtime policy. This review branch does not authorize or claim new CI execution. |

### Consistency issues identified in the draft itself

- Medical-history aggregate summary fields and revision history might duplicate authoritative state. WP01 should define one authoritative current revision with consistent derived summary/version; reject discrepancies and avoid parallel writes to duplicated data.
- The relationship between medical history, chart events, visits and notes must retain previous information without equating a historical finding with a currently reported condition. D02/D03/D04 determine which visible state is authoritative and which fields are clinician-entered.
- Visit finalization and note correction are coupled but distinct lifecycle operations: explicitly document required draft completeness/finalization rules and correction concurrency before implementing. Never change historical finalized content in place.
- An image metadata write and private object operation are not a single PostgreSQL transaction. Treat the approved synthetic storage adapter as an external boundary with durable staged/available/failure semantics; prove safe failure and retry separately. No production provider is implied.
- Sample routes in §6 are not an API freeze. Check existing API conventions and exact permission/record scope for all derived summary, image and offline routes. Provisional route naming is subject to architect review, not scope expansion.

### Additional targeted acceptance checks (supplement to the original 68, not executed)

These 12 supplemental scenarios tighten interface compatibility and evidence expectations. All existing T01–T68 remain unchanged and are mandatory as applicable. P04 now has **68 original + 12 supplemental = 80 planned scenarios**, plus expanded parameterized route/role/record tests. This is a planning count, not a count of existing or passed tests.

| ID | WP | Type | Expected outcome |
|---|---|---|---|
| T69 | 01 | A | Clinical uses existing module project and only approved Contracts dependencies; no duplicated assignment, patient or catalogue service. |
| T70 | 01/09 | I | Booking-specific lookup or general clinical.read/clinical.write permission alone does not grant clinical access; approved current record policy controls each request. |
| T71 | 01/09 | I | Clinical visit link with mismatched patient or disallowed record is refused; no unrelated appointment or billing changes. |
| T72 | 01/08 | I | Nested/parallel transaction participation is not introduced; business and audit roll back under one sequential outer coordinator. |
| T73 | 08/09 | I | Offline author and authenticated transmitter attribution are distinct and accurate under the approved policy; unknown cross-author operation is held/denied. |
| T74 | 08 | I/B | Existing P03 clients and reception copy remain compatible and clinical-data-free; validated clinical copy is separated even on shared device. |
| T75 | 08 | I | Oversize clinical projection fails safely and with no partial clinical disclosure; no unlimited offline record selection. |
| T76 | 08 | I | Typed clinical mutation validates canonical fields and existing operation-log/receipt path; unsupported operation is rejected without side effects. |
| T77 | 08 | I/B | Large exact row versions survive transport and receipt processing unchanged; invalid binding cannot advance sealed record state. |
| T78 | 02/06 | I | One authoritative medical-history revision and derived current state remain consistent after concurrent updates and transaction rollback. |
| T79 | 10 | A | Clinical line coverage at least 80%; missing clinical coverage fails closed; all four prior module floors remain mandatory. |
| T80 | 10 | A/B | Required actual clinical live suite and existing WP08 live suite both fail closed on missing environment/skips and produce exact-SHA evidence. |

### Entry sequence and decision handling

- WP01 must demonstrate contract compatibility, granularity of permissions, transaction ownership and migration conventions in design review; no implementation until D08.
- D01–D06 remain owner-reported earlier discussion only. No new clinical decision is inferred. Do not ask the owner to answer on behalf of qualified clinicians/architect/security reviewer. Collect actual specific outcomes, including explicit unknowns or conditions, through the existing consolidated checklist.
- D07 closed; billing P05, prescriptions excluded. D08 closed to implementation until exact P03 acceptance/E06 disposition, qualified current decision review and explicit authorization.
- No further owner decision is needed purely to record these design findings. The blocker is qualified current-plan evidence and P03 gate completion; do not repeat generic confirmation questions. No changes to contracts, source, migrations, tests, CI, provider, or deployment authorized by this supplement.

## 17. P03 dependency checkpoint (read-only verification, 25 December 2026)

GitHub reference inspection observed isolated candidate `feature/p03-wp08-final-acceptance-integration` at `a9b4d4eb39fa95f3c83b2c27d2ef64377011417f` and unified `feature/p03-patients-catalogue-appointments-offline` at its expected previous `933bf9a3c0083b6e90230a6b72b3b40cfcd9160e`. Comparison showed candidate descends from the previous unified head and both exact authorized sources `4753b344fd089fb7dc1e6adc56958b6d2111d582` and `ecffbb890e1a3915f7ad8d0735cf0e48de784640` (each behind_by 0 and merge base equal to source). Observations are point-in-time, not a future lease.

Candidate push CI [51809138960](https://github.com/Shiva721254/janaki-dental/actions/runs/51809138960) completed/success. Both jobs 160169822964 and 160169823063 and all listed required steps successful. Build job logs independently show 413/413 .NET (20 analyzer, 12 architecture, 208 unit, 173 integration; zero skipped), 47 offline browser tests none skipped, required live PG18/HTTPS/WASM 1 TAP none skipped, 974 JS functions zero violations, 9 matched migration scripts, 0 build warnings/errors, four coverage floors met (Access 96.41%, Patients 94.51%, Catalogue 88.61%, Appointments 97.54%), no reported vulnerable NuGet packages, and successful Docker Compose/role isolation checks. Docker build and runtime smoke plus Gitleaks steps completed/success. This is candidate CI, not post-update unified CI.

Antigravity owns the already authorized P03 integration track; no integration mutation was performed here. Recheck exact refs and gate evidence immediately before the conditional non-force update; if unified already at candidate, do not update again. If drift, hold and report. Post-update exact-SHA push CI remains required. E06 and formal P03 acceptance remain separate; no develop/main merge, recovery release implementation or provider authorization. Do not treat this read-only checkpoint as D08 authorization. P04 preparation is otherwise at its review gate; 80 planned scenarios remain, not executed. No new P04 application or CI changes.
