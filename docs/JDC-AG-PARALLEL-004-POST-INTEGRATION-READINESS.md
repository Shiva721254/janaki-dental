# JDC-AG-PARALLEL-004 / 005 — Post-Integration Readiness Pack (Rev 2)

- **Reverified Baseline:** `develop` @ `de66f3a118e93bd61ef89ca541d46469cd04a295` (PR #9 merged; Post-merge CI `51839242962` — **PASS**; supersedes `1fd998ac` / CI `51834317295`)
- **P03 Formal Acceptance Status:** **5/8 (WP01–WP05)** formally accepted; unified P03 candidate `a9b4d4eb39fa95f3c83b2c27d2ef64377011417f` (CI `51815445472`) is conditional technical evidence only; **E06 (`WP06-AT-04`, full `WP06-AT-12`) remains OPEN / HOLD** — requiring (1) qualified cryptographic specialist review of Rev 3 (`a31a202`/`73640a0`), (2) separate explicit owner implementation authorization, (3) actual synthetic E06 implementation and technical verification (`WP06-AT-04` and full `WP06-AT-12` with no shortcuts), and (4) separate formal P03 8/8 acceptance sign-off.
- **Scope:** Bounded readiness documentation only (`AG-15`–`AG-21`). No application code, migrations, `PROJECT_STATE.md` edits, merges, provider activation, real patient data, clinic bridge, external outreach, or deployment.

---

## 1. AG-15 — Remaining Accessibility Evidence (Manual Auditory Screen-Reader Gate)

- **Gate Status:** **OPEN (NOT EXECUTED)** — full WCAG 2.2 AA compliance is **not** claimed.
- **Environment Observed (25 Dec 2026):**
  - OS: `Microsoft Windows NT 10.0.26300.0`
  - Screen-reader binaries checked: `NVDA` (`C:\Program Files (x86)\NVDA\nvda.exe`) = **Not installed (`False`)**; `Windows Narrator` (`%WINDIR%\System32\Narrator.exe`) = **Present (`True`)**.
  - **Limitation:** Automated engineering sessions have no live human auditory output channel or interactive assistive-technology listener; non-interactive invocation of `Narrator.exe` would not constitute genuine human-verified speech/navigation evidence.
- **Prior Automated Evidence Retained (`2ecf96db` / `1fd998ac`):**
  - Chromium `Accessibility.getFullAXTree` verified semantic landmarks (`banner`, `navigation`, `main`, `contentinfo`, `complementary`), headings, form labels, and roles (103 AX nodes on `/`, 104 on `/Request`).
  - Responsive 30/30 (`0 px` overflow), footer `Privacy` link `49.3 × 44.0` CSS px across all 5 viewports, 0 automated contrast failures (min `5.89:1`), and keyboard focus verified.
- **Execution Forms:** See [JDC-MANUAL-ACCESSIBILITY-EVIDENCE-FORMS.md](./JDC-MANUAL-ACCESSIBILITY-EVIDENCE-FORMS.md) (all items blank / **NOT EXECUTED**).

---

## 2. AG-16 — WEB-01 Content Readiness Checklist (Owner Input Required)

No clinic facts are invented or published. All items map 1-to-1 to synthetic placeholders in `src/Janaki.Public.Web/Pages/`.

| Page / Surface | Required Owner Input | Confirmation Authority |
|---|---|---|
| **Global (`_Layout.cshtml`)** | Official clinic display name, tagline, canonical domain, approved meta descriptions, and launch-only decision to remove `noindex,nofollow` / `Disallow: /`. | Clinic Owner |
| **Home (`Index.cshtml`)** | Approved hero headline/summary, clinic city/neighbourhood label, and "Before your visit" summary copy. | Clinic Owner |
| **Treatments (`Treatments.cshtml`)** | Final public treatment categories, plain-language descriptions, indicative NPR fee ranges (or "subject to examination" wording), and non-medical-advice disclaimer. | Clinic Owner + Qualified Dentist |
| **Team (`Team.cshtml`)** | Verified dentist/staff names, roles, qualifications, Nepal Medical Council (NMC) registration numbers, approved NMC lookup link, and written staff publication consent. | Clinic Owner + Qualified Dentist (NMC-verified) |
| **Contact (`Contact.cshtml`)** | Verified clinic phone (`tel:`), official email (`mailto:`), street address, Kathmandu landmark, map link, weekly opening hours (including holiday/emergency note), physical accessibility info, and callback policy. | Clinic Owner / Clinic Operations |
| **Visit Request (`Request.cshtml`)** | Approved public treatment-category dropdown values, booking disclaimer ("request only, not a confirmed chair"), and callback consent text. *(Live clinic bridge `WP08`/`R9` remains separately held.)* | Clinic Owner + Clinic Operations |
| **Privacy (`Privacy.cshtml`)** | Real public website privacy notice: data controller details, retention period for visit requests, deletion/inquiry contact, and cookie/no-tracking statement. | Clinic Owner + Qualified Privacy/Legal Adviser |
| **Approved Media** | Clinic/team photos with written copyright + portrait consent, descriptive `alt` text for every image, and post-optimization re-test against **200 KB cold-cache AT09 budget** + TLS. | Clinic Owner + Staff Consent + QA (AT09 re-test) |

---

## 3. AG-17 / AG-18 — Consolidated Unresolved Decision & Gate Register

Consolidated from P00 (`docs/P00-ARCHITECTURE-VALIDATION.md`), P03 (`a9b4d4eb`), E06 (`73640a0`), P04 (`474f39bf`), P05 (`cf1562ff`), and P06 (`1fd998ac`).

### 3.1 Security, Cryptography & Offline Field Obligations (P00 / P03 / Cross-Phase)
| Gate / ID | Exact Canonical Scope | Required Evidence | Responsible Decision-Maker | Blocks |
|---|---|---|---|---|
| **P03 Formal Acceptance (5/8)** | WP01–WP05 formally accepted (5/8); WP06–WP08 formal acceptance pending E06 & field obligations | Closure of E06 (`WP06-AT-04`, full `WP06-AT-12`) + owner acceptance record | Owner + Independent Reviewer | Formal P03 8/8 closure; P04 `D08`; P05 `B10` |
| **E06 (`WP06-AT-04`, full `WP06-AT-12`)** | Controlled offline key recovery design, authorization, implementation, verification & formal acceptance (`a31a202` / `73640a0`) | (1) Written qualified cryptographic review of Rev 3 design, (2) separate explicit owner implementation approval, (3) actual synthetic implementation & technical verification (`WP06-AT-04`, full `WP06-AT-12`), and (4) separate formal acceptance sign-off | Qualified Cryptographic Reviewer + Owner + Independent QA Reviewer | P03 formal 8/8; P04 WP08; P05 WP06 |
| **V16** | Two-source clinic staff role & record-access confirmation (provisional permissions remain restrictive) | Written confirmation from 2 clinic sources (operations + dentist/owner) | Clinic Operations + Qualified Dentist + Owner | P04 WP01/WP09 (`D01`); P05 WP03/WP07 (`B03`) |
| **V18** | Real Kathmandu-to-EU connectivity, outage duration & shared-device measurements (2 sources) | Field measurements of clinic network reliability & shared-desk workflow | Clinic Operations + Owner | Production offline tuning; P04 WP08; P05 WP06 |
| **OP-02** | Written EU provider verification (5 PostgreSQL 18 guarantees + 2nd immutable EU backup provider + KMS) | Written provider SLA, PG18 guarantees, immutable backup & KMS evidence | Owner + Security/Ops Reviewer | Production provisioning (P07) |
| **OFF-02** | Interactive installed-PWA `navigator.storage.persist()` verification in Chrome & Edge on real clinic workstations *(P00 headless proof returned `persist() DENIED`; non-persistent/evicted UI warning banner mandatory)* | Installed Chrome & Edge `persist()` test results + eviction warning verification on clinic PCs | Clinic Operations + QA Reviewer | P07 production readiness; P04 WP08; P05 WP06 |
| **OFF-05** | Full OS reboot durability verification *(P00 proved browser `SIGKILL` only, NOT full machine reboot)* | Queued encrypted outbox survives full OS reboot, remains readable offline after unlock, and reconciles on reconnect | Clinic Operations + QA Reviewer | P07 production readiness; P04 WP08; P05 WP06 |

### 3.2 P04 Clinical Module (`JDC-P04-PREP-001` rev 0.6 — `D07` Closed: Billing in P05, Prescriptions Excluded)
| ID | Decision Scope | Required Evidence | Decision-Maker | Blocks |
|---|---|---|---|---|
| **D01** | Clinical role/record matrix (assignment, historical read, assistant scope, minimal reception summary) | Written checklist sign-off reconciling `V16` | Owner + Qualified Dentist + Operations | P04 WP01, WP09 |
| **D02** | Medical history vocabulary (allergies, illnesses, medicines, unknown/not-asked/none states) & recorder roles | Written clinical specification | Qualified Dentist | P04 WP02 |
| **D03** | Adult/primary tooth chart notation, surfaces, finding/procedure codes, correction semantics | Written clinical specification | Qualified Dentist | P04 WP03 |
| **D04** | Visit draft/finalization lifecycle, immutable correction lineage, paper provenance & retention | Written clinical + owner decision | Qualified Dentist + Owner | P04 WP04, WP06 |
| **D05** | X-ray/photo formats, size limits, diagnostic fidelity, access & retention rules | Written clinical + owner decision | Qualified Dentist + Owner | P04 WP07 |
| **D06** | Clinical offline scope (visit-note draft only, no historical images) & E06/`V18`/`OFF-02`/`OFF-05` boundary | Written clinical + architect + security sign-off | Owner + Architect/Security + Dentist | P04 WP08 |
| **D08** | Final P04 implementation gate (accepted P03 baseline, independent architect review, explicit go) | Formal owner authorization record | Owner (+ Independent Architect) | **All P04 application code** |

### 3.3 P05 Billing Module (`docs/P05-PREPARATION-AND-ACCEPTANCE-PLAN.md`)
| ID | Decision Scope | Required Evidence | Decision-Maker | Blocks |
|---|---|---|---|---|
| **B01** | NPR decimal scale/rounding, discounts, tax fields, invoice/receipt wording | Written Nepal accounting specification | Owner + Qualified Nepal Accountant | P05 WP01, WP02 |
| **B02** | Legal/business invoice numbering, issue date, gaps, cancellation & restore semantics | Written accounting + owner policy | Owner + Qualified Nepal Accountant | P05 WP02 |
| **B03** | Billing role permissions, overpayments/credits, payment conflict rules (default deny) | Written ops + accounting matrix (`V16`) | Owner + Clinic Ops + Accountant | P05 WP03, WP07 |
| **B04** | Allowed payment methods, manual QR reference recording, duplicate policy, reports | Written ops + accounting policy | Owner + Clinic Ops + Accountant | P05 WP03, WP05 |
| **B05** | Discount/reversal maker-checker limits, reasons, immutable original & retention | Written accounting + owner policy | Owner + Accountant | P05 WP04 |
| **B06** | Offline billing scope, temporary receipt semantics & E06/`V18`/`OFF-02`/`OFF-05` boundary | Written architect + security + owner sign-off | Owner + Architect/Security + Ops | P05 WP06 |
| **B07** | Full export manifest, fresh-MFA owner delivery, privacy & financial/clinical separation | Written privacy + accounting sign-off | Owner + Privacy/Accounting Adviser | P05 WP08 |
| **B08** | Independent backup/restore RPO/RTO targets, ownership & key/provider evidence | Written ops + security specification | Owner + Ops/Security Reviewer | P05 WP09, P07 |
| **B09** | Cross-module reference policy & exact accepted P03/P04 baseline contracts | Independent architecture sign-off | Independent Architect + Owner | P05 WP01 |
| **B10** | Final P05 implementation gate after P03/P04 acceptance & `B01–B09` closure | Formal owner authorization record | Owner | **All P05 application code** |

### 3.4 P06 Public Website Remaining Publication Gates
| Gate | Requirement | Required Evidence | Decision-Maker | Blocks |
|---|---|---|---|---|
| **WEB-01** | Verified clinic facts, NMC profiles, privacy notice, approved media | Completed AG-16 checklist + AT09/AT10 re-test with real media/TLS | Owner + Dentist + Privacy Adviser | Public website launch |
| **Manual AT** | Auditory screen-reader pass (Narrator/NVDA + mobile TalkBack/VoiceOver) | Completed [JDC-MANUAL-ACCESSIBILITY-EVIDENCE-FORMS.md](./JDC-MANUAL-ACCESSIBILITY-EVIDENCE-FORMS.md) | Owner / QA Reviewer | Full WCAG 2.2 AA claim |
| **WP08 / R9** | Live public-request → clinic reception bridge | Separate design/security approval after P03 acceptance | Owner + Architect/Security | Public-to-clinic handoff |
