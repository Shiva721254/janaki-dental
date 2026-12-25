# JDC-P06-PLAN-001 — Public Website implementation plan (Rev 1, proposed)

Date: 25 December 2026 | Project: Janaki Dental Clinic | JDC-ARCH-001 Rev 1.0, ADR-04/06/10/12, SS-STD-001 v1.0.
Status: **Owner review required; no implementation authorized by this document.** Recommend executing the isolated synthetic public-site slice only after explicit owner approval, while P03 recovery, V16/V18 and all protected gates stay open.

## 1. Starting point and dependency decision

The [roadmap](ROADMAP.md) explicitly allows P06 earlier after P00 approval, isolated from clinical data. P00/P01/P02 are accepted; P03 conditional milestone is recorded separately in [JDC-P03-CM-001](P03-CONDITIONAL-MILESTONE-DECISION.md), with 5/8 formal WP acceptance and mandatory E06 open. This approval path is not a P03 acceptance waiver.

Proposed future branch: `feature/p06-public-website-synthetic`, created only after scope approval from reverified accepted `develop` at `46f559dcc6d3f6fbdf040cf426e10a3935ff70ef`. Exact push CI [51440013258](https://github.com/Shiva721254/janaki-dental/actions/runs/51440013258) reconfirmed successful. If develop advances, pause, review candidate and green required CI, obtain any necessary revised approval; never silently inherit or merge the unaccepted P03 feature or review branches. Implementation branch is not created now. Existing `src/Janaki.Public.Web` at develop is ASP.NET Core Razor Pages .NET 10 skeleton with Index/Privacy and health endpoint, zero clinic/module/infrastructure references. Retain the accepted architecture and project instructions.

| Workstream | Dependency / decision |
|---|---|
| Standalone public information pages and synthetic request intake | Can proceed after this plan's explicit scope approval; not contingent on E06/V16/V18. |
| Public database | Disposable isolated development PostgreSQL 18 only, separate database/login/schema/migrations; no production provider. |
| Bridge interoperability preparation | Public-side contract/evidence using isolated synthetic fixtures only. No clinic worker, actual bridge exposure or clinic-side writes. |
| Restricted real clinic integration / R9 | HOLD: requires separate design/permission/workflow and integration authorization with appropriate clinic-side baseline, V16/V18 implications resolved, real PG18/HTTPS boundary tests; no coupling by convenience. |
| Real publication/intake | HOLD: verified WEB-01 facts/content, privacy/retention/legal review, V1–V20 applicable checks, OP-02/operational/hosting/backup/security acceptance and explicit release approval. No real data, real patient contact, or provider activation. |

## 2. Scope and requirements traceability

V1 target is mobile-first public information and appointment-request site for the Kathmandu clinic. Appointment requests are **requests only**, not booked appointments or confirmations. Visitors never need clinic accounts. English and Western calendar first (roadmap R18/R19); prepare locale-friendly resource/content structure without making Nepali or Bikram Sambat a delivery commitment. No clinical advice, diagnosis, medical record, uploads, patient account, live availability, payment, telemedicine or real booking, native app, SaaS, or new public-facing administrative login in this bounded slice. Real facts and health content must be approved and evidenced before publication: placeholders explicitly tagged synthetic, no fabricated names, credentials, treatment claims, prices, address, opening hours, or testimonials presented as true.

| Requirement | Proposed P06 coverage |
|---|---|
| R1 | Public treatments, dentist/profile and opening-hours views using clearly synthetic approved-state fixtures; real facts held under WEB-01. |
| R2 | Contact page and one-tap telephone/email/map actions; test only safe synthetic link targets without external activation. |
| R3 | Minimal synthetic request form: treatment/category, preferred date, contact telephone, optional name only if justified; no sensitive clinical free text, no availability promises. |
| R4 | Form-adjacent plain-language privacy information and accessible privacy page; provisional mock wording marked review pending; no legal compliance claim. |
| R5 | Mobile-first 320/360/375px and desktop checks; target WCAG 2.2 AA with documented manual and automated evidence. |
| R9 | Bounded public-side export/acknowledgment contract design and fixture validation only; actual clinic-side import/appointment conversion separately held. |
| R21 | Fictional NPR price-range fixtures with final price after examination notice; real prices require owner approval. |
| R29 | Clear failure/uncertain-state feedback, preserve form answers in the current flow, idempotent retry of the same request; no storage or logs of unnecessary sensitive data. |
| R30 | Dentist qualification/NMC registration display slots and approved Council lookup-link pattern; no invented credentials or publication of real profiles. |
| R31 | Request for another person (e.g. child/parent), collect only necessary nonclinical synthetic relationship/contact fields; no child identity profiles or clinical history. Real collection requires privacy/workflow approval. |
| R32 | First-load transferred budget ≤ 200 KB on cold cache, including app-requested assets; report units/measurement method and simulated 1.6 Mbps result. |
| R33 | Unique titles/meta, semantic headings, structured-data validation and sitemap/robots preparation; hreflang only for actual available language alternatives. No public registration, indexing, Google Business change or real domain claim. |

## 3. Architecture, data and privacy boundaries

- Maintain standalone `Janaki.Public.Web` Razor Pages and its own presentation, application, domain and infrastructure responsibilities within the public project as appropriate; thin PageModels, injected focused service/repository contracts, DTOs, explicit mapping, constructor DI, SOLID/DRY/KISS/YAGNI, async I/O and cancellation. Handwritten methods/functions/constructors/accessors/tests follow strict ≤10 implementation-line SS-STD-001 rules. Do not invent needless projects/layers or depend on clinic implementations; no reference to Janaki.Clinic.*, Janaki.Modules.*, Janaki.Infrastructure, or internal clinic tables/API. Only separately reviewed minimal neutral wire contracts if later necessary; no change to shared clinic contracts in first batch.
- Public database is separate from all clinic databases, including local disposable equivalent. Least-privilege app and migration roles, access only to public content and request data; no clinic credentials, clinical objects, shared auth session, cross-database queries, or outgoing live integrations. Public content uses separate public projection with explicitly approved state/version, never direct catalogue clinical reads. No direct website-to-clinic calls; no direct access to private clinical image storage. Future clinic-side pull-only import with stable external request ID and durable acknowledgement, manual staff conversion, and restricted approved-content publication must preserve ADR-04; not built now.
- Design public content entities/projection (treatments, price-range display, provider metadata, opening/location/contact facts) and independent appointment request records with unique external ID, fingerprint/idempotent repeat semantics, timestamp in UTC for stored events and Asia/Kathmandu display for preferred day. Request states distinguish received from confirmed; no autonomous notification, confirmation, medical record or clinic-side status requirement in this batch.
- Minimize fields; no personal/health details in logs, URL query, analytics or persistent browser storage. Validate server-side, output encode, protect ordinary form submissions, enforce bounded request input/pace, and apply appropriate response cache/privacy/security controls; use only non-sensitive synthetic test records and isolated local config. No production SMTP/SMS/maps/tracking keys, real contacts, third-party uploads, credentials, analytics/cookies or live provider interactions. Real retention/deletion policy and lawful processing basis require owner's specialist/legal review before real intake; not prescribed by this plan.
- Design visual style mobile-first, accessible, original and lightweight. Use local, appropriately licensed or synthetic assets and clear content placeholders. Public deployment/artifact independent; no production configuration, DNS, publishing or release actions. Retain existing CI action policy and all original tests; no test exclusions or threshold weakening.

## 4. Proposed work packages and dependencies

| WP | Proposed deliverable (upon separate approval) | Dependency | Exit evidence |
|---|---|---|---|
| P06-WP01 | Confirm branch baseline, public-only reference/dependency boundaries, requirements/facts checklist and page inventory; establish targeted test plan. | Owner approves bounded slice | Exact accepted base; reproducible public skeleton and isolation guard. |
| P06-WP02 | Accessible shared Razor layout, responsive navigation and public information pages (home, treatments, profiles, hours/contact, privacy); clearly synthetic catalogue fixture and local assets. | WP01 | Rendered pages, semantic navigation, empty/unavailable states, no fake real facts. |
| P06-WP03 | Public-only synthetic data model, repo/service contracts and disposable PG18 persistence/migration isolation; public content projection and request record semantics. | WP01 | Public-only access/roles verified, schema and idempotent persistence tests, no clinic dependencies. |
| P06-WP04 | Synthetic appointment request form, preferred date/treatment/contact and on-behalf option; privacy notice, server validation, accessible outcomes and no automatic confirmation. | WP02/03 | Real rendered form and synthetic PG18 persistence; success/invalid/uncertain behavior verified. |
| P06-WP05 | Reliable retry, public-side restricted bridge contract fixture and documentation. No clinic worker or live connector. | WP03/04 | Same request safely repeated, mismatched request rejected, original payload preserved, no clinic coupling. |
| P06-WP06 | Mobile/accessibility, local performance and SEO preparation; asset budget and no external network actions. | WP02/04 | Cold load ≤200 KB, responsive and keyboard/screen-reader evidence, metadata valid and locale limitations recorded. |
| P06-WP07 | Full public-slice security/privacy/architecture regression, SS-STD-001 checks, exact-SHA CI, consolidated review and evidence records. | WP01–06 | Mandatory tests with actual observed results and residual obligations; CI green on exact final branch SHA. |
| P06-WP08 | Actual restricted clinic bridge/import, approved public content publication, operational readiness. | Separate future approval and clinical dependencies | **HOLD; not included in proposed WP01–07 approval.** |

WP02 and WP03 can be prepared independently after WP01 with distinct file ownership and shared interfaces reviewed first. WP04/05 depend on tested public storage/contract results; WP06 begins with WP02 and finishes on final integrated candidate. Do not merge any branch upon completion; separate owner acceptance and integration permission required. Time estimates are intentionally not invented; report estimates when scope and fixtures are verified.

## 5. Acceptance checklist (proposed, unexecuted)

| ID | Evidence and expected outcome |
|---|---|
| P06-AT01 | Real rendered navigation, treatment/dentist/contact/price/privacy pages display only approved-state synthetic data; unavailable or missing facts are visibly handled; no false clinical claims. |
| P06-AT02 | On 320/360/375px and desktop, no clipping or horizontal overflow in applicable views, usable touch/keyboard/focus, accessible labels/errors/status, contrast and zoom; manual screen-reader notes with environment, actual observations and limitations; no fabricated conformance. |
| P06-AT03 | Contact/link target assertions use safe synthetic values without dialing, email, map lookup or external provider calls. |
| P06-AT04 | Valid synthetic self/on-behalf request stores exactly one public request in real isolated PG18, returns received-not-booked status with accessible confirmation, no clinic-side mutation. |
| P06-AT05 | Invalid, missing, excessive or disallowed fields fail safely; no inappropriate data in URLs, logs or unauthorized reads; privacy notice/page accessible. |
| P06-AT06 | Lost/failed response and safe retry preserve form values in active flow; repeated identical synthetic request remains one persisted record; changed-content repeat rejected and safe feedback; no unsupported confirmation. |
| P06-AT07 | Public-only role, dependency, packaging and data-path isolation; website cannot reach/access clinic API/DB/private images with public credentials; no clinic project references or production configuration. Use local disposable fixtures, no probing real assets. |
| P06-AT08 | Public-side contract fixture proves stable external ID and explicit proposed acknowledgment semantics; no actual clinic worker/R9 closure claimed. Future live bridge gate stays open. |
| P06-AT09 | Cold-cache transferred first-load budget ≤200 KB on representative pages incl. fonts/images/scripts/styles/requests; capture exact measurement and simulated 1.6 Mbps network result, separate from V18 real measurement. |
| P06-AT10 | Metadata, semantic content and structured-data validation using synthetic fixtures; no real indexing, domain association, GBP modification or unapproved disclosure. |
| P06-AT11 | Existing full required CI unchanged and green on exact candidate; targeted .NET unit/integration/architecture/rendered browser checks, meaningful ≥80% business/application line coverage with justified exclusions, 10-line analyzers, formatting, build, dependency/secrets scans, Docker isolation as applicable. No skipped required evidence. |

Log exact SHA, expected vs actual, test/environment/date and limitations. Use synthetic data only. Existing baseline CI is not evidence that these future tests passed. No final P06 acceptance until all applicable gates, including the separately held integration/operational scope, are evidenced and owner accepts; standalone slice may be considered conditionally with the outstanding items explicitly open, never silently waived.

## 6. Gate register and separate owner decisions

| Gate | State now |
|---|---|
| Conditional P03 technical milestone recognition | Proposed separately; E06 and explicit AT-04/full AT-12 OPEN, 5/8 formal acceptance |
| P06 WP01–WP07 bounded synthetic implementation | PROPOSED — owner approval pending |
| P06 WP08 actual restricted bridge, clinical-side changes and R9 full evidence | HOLD — separately reviewed clinical-side baseline/permissions/workflow including V16/V18 implications |
| WEB-01 factual content, real NMC/price/location/contacts and clinic fact approvals | OPEN — synthetic fixtures only; no external outreach or publication |
| Legal/privacy including retention and actual public intake, provider and operational readiness | OPEN — separate review and explicit authorization |
| E06 specialist decision, production recovery provider, V16/V18, OP-02, OFF-02/OFF-05, KMS/restore, breached-password screening and P00 proof-server cleanup | OPEN; no changes or waivers |
| P04/P05 implementation, protected/unified merges, public deployment/DNS, actual release | HOLD |

Owner approval text (recommended, not yet given): “I approve JDC-P06-PLAN-001 WP01–WP07 only for isolated synthetic public website implementation from the reverified accepted develop baseline, without any clinic-side changes or actual bridge. Preserve SS-STD-001, tests, privacy and isolation, report exact-SHA CI and consolidated review; no real patient information, provider activation, publication, deployment, P04/P05 implementation or merges. E06 and all existing gates remain OPEN.”

Owner decision and date: Pending. Separate review of any unresolved scope question before coding. The implementation and acceptance gates are not implied by this plan or the conditional P03 record.
