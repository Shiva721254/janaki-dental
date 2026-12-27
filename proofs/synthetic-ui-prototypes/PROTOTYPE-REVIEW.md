# Janaki Dental — Isolated synthetic prototype review and fixture contract

**Status:** Review plan only. The checklists below are acceptance *candidates* for prototype UX review. No tests were executed in authoring this document, and this document grants no formal work-package acceptance.

**Authorized scope:** Standalone synthetic clinic/staff desktop UI and companion mobile UI prototype development and verification. No live API integration, repository merge, deployment, actual appointment creation, patient data, payment activation, change to existing staging or any other service, or real offline implementation is authorized. No real sign-in or authorization/session behavior is implemented by a role-control mock.

## 1. Baseline and reconciliation

| Reference | Scope and limitation |
|---|---|
| Current verified develop | `e9f6483fefd9e0b4e95b987b4e522005c0352e54`; post-merge CI `52111781676` passed. This is the application baseline; not evidence about new prototype files. |
| Readiness review branch | `review/jdc-parallel-ui-readiness-20261227`, head `de8caa21a6fe27df72c2dc80cd8dfadd816c97fc`. Companion readiness documents: `docs/parallel-ui-readiness/CLINIC-UI-READINESS.md`, `MOBILE-PWA-READINESS.md`, `P03-GATE-READINESS.md`. These define proposed information architecture and gate-aware sequencing, not permission to integrate. |
| Bounded hosted PWA proof | `52111730440`: shell in five viewports, ICU static byte/type, manifest and startup checks. Service worker bypassed; does not certify the prototypes or installed/offline behavior. |
| Engineering standard | SS-STD-001 v1.0: MVC, SOLID, DRY; interfaces for service/repository boundaries; maximum 10-line methods. An isolated HTML mock is not a substitute for application architecture acceptance. |

Recheck these identifiers whenever actual repository integration is later authorized. This document uses the verified handover/readiness evidence for review scope and does not attest a fresh remote CI run for the prototype.

## 2. Shared fictional fixture contract

Every surface that displays patient, appointment or price data must visibly identify the entire experience as synthetic. Example notice: **Synthetic prototype — fictional data; no real records, bookings or payments.** Do not introduce realistic identifiers, contact details, patient histories, diagnoses, images of individuals, or authentic clinic fees.

### Shared patients

| Identifier | Display label |
|---|---|
| JD-1001 | Demo Patient A |
| JD-1002 | Demo Patient B |
| JD-1003 | Demo Patient C |
| JD-1004 | Demo Patient D |

These IDs and names are deliberately fictional. A patient registration simulation may create additional clearly marked synthetic records in memory; no name or contact from real life is needed. If a form must demonstrate an email, use an `example.invalid` value; prefer dummy placeholders instead of phone numbers or full addresses.

### Shared treatment catalogue

| Treatment | Duration | Illustrative amount |
|---|---:|---:|
| Consultation | 30 min | NPR 500 |
| Cleaning | 45 min | NPR 1,500 |
| Filling | 45 min | NPR 2,000 |
| Follow-up | 20 min | NPR 300 |

These amounts are invented **demo prices**, not a claim about Janaki Dental Clinic or an offer for care. No charging, billing, diagnosis, medical advice or treatment instruction.

### Schedule and state

- Shared sample day: **27 Dec 2026**, Asia/Kathmandu timezone, i.e. Nepal clinic-local time. Use explicit timezone/date labels where ambiguity matters; browser-local time must not silently change the displayed fixtures.
- Appointment rows reference only shared synthetic patients and catalogue treatments. If timestamps differ between demonstrations, present them as synthetic scenarios, not discrepancies in real records.
- Status language should reflect intended UX, e.g. Scheduled, Checked in, Completed, Cancelled, or an explicitly simulated conflict. Do not equate any in-memory edit with an accepted clinic record.
- Each prototype is independently runnable; no synchronization between files, cross-tab coordination, API receipts, persistent queue, storage or offline claim.
- All edits reset on page reload; a visible reset control, if offered, resets the fictional state only. Use safe local feedback such as “Demo appointment updated — no booking was sent.”

## 3. Expected UX and control review

| ID | Surface / control | Expected behavior | Evaluation at plan authoring |
|---|---|---|---|
| U01 | Clinic navigation | Reception overview, patient directory, treatment catalogue and appointment day/schedule views are understandable and navigable; active state and heading agree. | NOT RUN |
| U02 | Clinic patient search | Matches fixture identifier/name; no-match and cleared states are apparent; results expose minimal synthetic fields. | NOT RUN |
| U03 | Clinic registration demonstration | Label required fields; valid fictional input produces only a transient result; invalid/empty input shows actionable inline feedback; cancellation does not mutate records. | NOT RUN |
| U04 | Clinic catalogue | Treatment labels, duration and NPR amounts match shared fixtures, price disclaimer visible. Any search/filter/selection control behaves as labelled. | NOT RUN |
| U05 | Clinic schedule | Demo patient and treatment association is clear, date/time labelled; controls actually offered perform their advertised local change. No live creation/reschedule/cancellation. Incompatible state or conflict is explained without optimistic success. | NOT RUN |
| U06 | Mobile navigation | Compact agenda, patient search/directory and catalogue; in-flow nav, page heading and visible active state correspond; controls remain reachable at small viewport and with keyboard. | NOT RUN |
| U07 | Mobile schedule/search/catalogue | Same four base patient and treatment fixtures; exercise search, filter, empty state, select/cancel and any mutation controls offered; no false confirmation or live request. | NOT RUN |
| U08 | Role semantics | Role-aware labels or toggles, if present, demonstrate only UI persona distinctions. Role-restricted/demo denial states do not expose hidden detail. No claim of actual security, authentication or server enforcement. | NOT RUN |
| U09 | Mini-screen feedback | Focus restoration after dialogs/cancel, announced local success/failure, explicit status text, errors not solely color-coded; no overlay obscures navigation or controls. | NOT RUN |
| U10 | Reset/memory isolation | Edit, navigate, reset/reload and compare seed state; independent files do not silently share state. | NOT RUN |

Controls not offered in a given prototype are documented as design omissions or out of scope, not passed. A prototype may purposely omit role switching, registration, mutation, or conflict handling; review and report that omission against readiness scope. Buttons presented as actionable must work; avoid inert “coming soon” controls unless visibly disabled and labelled.

## 4. Isolation, privacy and maintainability checklist

| ID | Check | Pass expectation | Status |
|---|---|---|---|
| I01 | Network and external assets | Source inspection and browser network log show no fetch/XHR/WebSocket/EventSource/sendBeacon, remote assets/fonts/URLs, live endpoints or form actions. Open locally; only local document/resources expected. | NOT RUN |
| I02 | Data persistence | No local/session storage, IndexedDB, Service Worker registration, Cache API, cookies, file writes, credential handling, real record export or durable queue. Reload returns to seed. Browser cache of local file is not an implemented offline feature. | NOT RUN |
| I03 | Data review | Seed and all displayed messages clearly fictional; no real patient attributes, secrets, endpoints or payment requests. No user-supplied real data requested. | NOT RUN |
| I04 | Unsafe claims | No live-connection, offline durability, real authentication, accepted records, clinical readiness, or deployment claims. Distinguish simulated statuses. | NOT RUN |
| E01 | Method length | Review each handwritten method/function, including callbacks and test helpers, versus project's SS-STD-001 checker: maximum 10 physical implementation lines; no minification or artificial packing to bypass. Any unverified checker semantics or violations documented. | NOT RUN |
| E02 | Separation and reuse | Presentation, plain fixture data, state/operations and rendering helpers distinct; DRY and meaningful names. If service/repository mocks use interface-like boundaries, document them. Actual MVC/backend service/repository interfaces require later app integration review. | NOT RUN |
| E03 | Static correctness | JS syntax check on actual generated scripts, meaningful IDs/labels, no duplicate IDs, no uncaught errors observed under executed browser interactions. Syntax alone does not establish behavior or accessibility. | NOT RUN |

## 5. Accessibility and responsive evidence

Use CSS viewport checks separately from actual browser zoom and manual assistive technology verification. Prefer same branded visual tokens as readiness packet (ivory #FBF7F0, teal #15574E, ink #253E38), but test actual rendered text, controls and interaction states; colors alone are not proof of contrast.

| ID | Test | Required observation | Status |
|---|---|---|---|
| A01 | 320, 360, 375, 768 and 1280 CSS px | Inspect both prototype shells where applicable; no unintended full-page horizontal overflow, clipped labels, overlapping controls or lost actions. A genuinely wide data region, if used, has clear local scrolling and an accessible name. | NOT RUN |
| A02 | Real browser zoom 200% and 400% reflow | Actual browser zoom, not CSS emulation. At 400% on a typical 1280 CSS px starting window, check resulting layout/focus including local scroll exceptions. | NOT RUN |
| A03 | Keyboard-only | Tab and Shift+Tab sequence; visible focus; skip link or useful landmark navigation; keyboard native activation; no trap; Escape/focus return for modal patterns if used. | NOT RUN |
| A04 | Semantic HTML | Logical single primary heading/landmarks; buttons/links used appropriately; input labels and errors associated; meaningful active/current state; appropriate live regions; aria attributes reflect actual interaction. | NOT RUN |
| A05 | Color and focus | Text/UI contrast measured for actual states; status not color-only; visible focus and forced-colors/high-contrast behavior. | NOT RUN |
| A06 | Real touch/soft keyboard | Supported physical phone portrait/landscape, controls reachable, ideally ~44 CSS px touch target when feasible, software keyboard does not hide controls. | NOT RUN |
| A07 | Assistive technology | Actual supported screen reader/browser versions and manual spoken feedback for landmarks, labels, updates, errors and dialogs; no sensitive disclosure. | NOT RUN |

A local mocked PWA does not demonstrate manifest integrity, installation, service worker, offline synchronization, encryption, durability, cold reboot, real-device field acceptance or production security. Automated page/DOM checks, synthetic viewport checks, and manual keyboard/AT evaluation are different evidence types.

## 6. Evidence template and decision criteria

For each performed check, retain:

- Exact artifact filename and SHA-256; source reference if relevant. Browser/runtime version, OS, viewport/zoom and input method.
- Check ID, scenario and expected outcome, observed actual outcome, evidence path or log, reviewer and timestamp.
- PASS only for the exact check executed; FAIL for discrepancy; NOT RUN for unexecuted/manual pending; N/A only with documented rationale.
- Distinguish author tests, independent reviewer observations, automated syntax/source inspection, automated browser tests and physical-device/AT review.
- Record limitations and any skipped interactions explicitly, including non-offered controls. A qualified review can approve the mock UX while preserving unexecuted integration evidence and formal work-package gates.

## 7. Formal acceptance gates — unchanged

- P00, P01, P02 accepted; P03 5/8 formal WP01–WP05 accepted, conditionally recognized, not fully accepted.
- P04 and P05 remain held at outstanding decision/validation gates.
- P06 standalone synthetic WP01–WP07 conditionally accepted; scope does not extend to integrated acceptance.
- E06 specialist decision, WP06-AT-04, full WP06-AT-12, remaining exact candidate WP06 AT01–AT20, WP07/E07 integrated staff workflow and accessibility, WP08/R9, V16, V18 and all outstanding original work-package/field/operational gates remain mandatory. OFF-02, OFF-05, OFF-06, OP-02 evidence is not substituted by a local UI.
- No production release, real patient data, live appointment submission, payment activation, unattended deployment, merge or deployment. The restricted staging release remains a separate release decision; this work neither prepares nor executes it.

**Recommended next review:** execute isolated prototype source/browser checks and independent UX inspection on the exact artifact hashes; collect owner design feedback. If approved, plan application-specific synthetic integration in an isolated branch only after applicable authorization, preserving all historical and outstanding gate criteria.
