# JDC-AG-PARALLEL-004 — Post-Integration Readiness Pack

- **Baseline:** `develop` @ `1fd998ac9f452a8f62bf4dec885b36a3c4606958` (Post-merge CI `51834317295` — PASS)
- **Scope:** Bounded readiness documentation only (`AG-15`, `AG-16`, `AG-17`). No application code, migrations, `PROJECT_STATE.md` edits, merges, provider activation, real data, or external outreach.

---

## AG-15 — Remaining Accessibility Evidence (Manual Auditory Screen-Reader Gate)

- **Gate Status:** **OPEN (NOT EXECUTED)** — full WCAG 2.2 AA compliance is **not** claimed.
- **Environment Observed (25 Dec 2026):**
  - OS: `Microsoft Windows NT 10.0.26300.0`
  - Screen-reader binaries checked: `NVDA` (`C:\Program Files (x86)\NVDA\nvda.exe`) = **Not installed (`False`)**; `Windows Narrator` (`%WINDIR%\System32\Narrator.exe`) = **Present (`True`)**.
  - **Limitation:** This automated engineering session has no live human auditory output channel or interactive desktop assistive-technology listener; running `Narrator.exe` non-interactively would not produce genuine human-verified speech/navigation evidence.
- **Prior Automated Evidence Retained (`2ecf96db` / `1fd998ac`):**
  - Chromium `Accessibility.getFullAXTree` verified semantic landmarks (`banner`, `navigation`, `main`, `contentinfo`, `complementary`), headings, form labels, and roles (103 AX nodes on `/`, 104 on `/Request`).
  - Responsive 30/30 (`0 px` overflow), footer `Privacy` link `49.3 × 44.0` CSS px across all 5 viewports, 0 automated contrast failures (min `5.89:1`), and keyboard focus verified.
- **Owner/QA Closure Protocol (5–10 minutes on Windows with Narrator `Win+Ctrl+Enter` or NVDA, plus TalkBack/VoiceOver mobile spot-check):**
  1. Start local `Janaki.Public.Web` synthetic preview and open `/`, `/Treatments`, `/Team`, `/Contact`, `/Request`, `/Privacy`.
  2. Verify landmark jump (`D` / Narrator landmark mode), heading hierarchy (`H`), and `Skip to content` activation lands inside `<main>`.
  3. On `/Request`, navigate every field with `Tab`, confirm label + required/option speech, test `<input type="date">` spinbuttons + picker announcement, and verify error/status message speech on invalid and valid synthetic submission.
  4. Record screen reader version, browser version, date, and observed issues (if any) before marking the manual AT gate closed.

---

## AG-16 — WEB-01 Content Readiness Checklist (Owner Input Required)

No clinic facts are invented or published here. All items map directly to the current synthetic placeholders in `src/Janaki.Public.Web/Pages/`.

| Page / Surface | Required Owner Input | Confirmation Authority |
|---|---|---|
| **Global (`_Layout.cshtml`)** | Official clinic display name, tagline, canonical domain, approved meta descriptions, and decision to remove `noindex,nofollow` / `Disallow: /` only at launch. | Clinic Owner |
| **Home (`Index.cshtml`)** | Approved hero headline/summary, clinic city/neighbourhood label, and "Before your visit" summary copy. | Clinic Owner |
| **Treatments (`Treatments.cshtml`)** | Final list of public treatment categories, plain-language descriptions, indicative NPR fee ranges (or "subject to examination" wording), and non-medical-advice disclaimer. | Clinic Owner + Qualified Dentist |
| **Team (`Team.cshtml`)** | Verified dentist/staff names, roles, qualifications, Nepal Medical Council (NMC) registration numbers, approved NMC verification link, and written staff publication consent. | Clinic Owner + Qualified Dentist (NMC-verified) |
| **Contact (`Contact.cshtml`)** | Verified clinic phone number (`tel:`), official email (`mailto:`), physical street address, Kathmandu landmark, approved map link, weekly opening hours (including public-holiday/emergency note), physical accessibility info, and callback response-time policy. | Clinic Owner / Clinic Operations |
| **Visit Request (`Request.cshtml`)** | Approved public treatment-category dropdown values, booking disclaimer ("request only, not a confirmed chair"), and callback consent text. *(Live clinic bridge `WP08`/`R9` remains separately held.)* | Clinic Owner + Clinic Operations |
| **Privacy (`Privacy.cshtml`)** | Real public website privacy notice: data controller details, retention period for visit requests, contact channel for data deletion/inquiries, and cookie/no-tracking statement. | Clinic Owner + Qualified Privacy/Legal Adviser |
| **Approved Media** | High-resolution clinic/team photos with written copyright + portrait consent, descriptive `alt` text for every image, and post-optimization check against the **200 KB cold-cache AT09 budget** (and TLS re-measurement). | Clinic Owner + Staff Consent + QA (AT09 re-test) |

---

## AG-17 — Consolidated Unresolved Decision & Gate Register

Consolidated from P03 (`a9b4d4eb`), E06 (`73640a0`), P04 (`474f39bf`), P05 (`cf1562ff`), and P06 (`1fd998ac`).

### 1. Security, Cryptography & Offline Operations (P03 / Cross-Phase)
| Gate / ID | Unresolved Requirement | Required Evidence | Responsible Decision-Maker | Blocks |
|---|---|---|---|---|
| **E06 (`WP06-AT-04`, full `WP06-AT-12`)** | Controlled offline key recovery design & release authority (`73640a0` specialist intake) | Written qualified cryptographic review of Rev 3 design + separate owner implementation approval | Qualified Cryptographic Reviewer + Owner | P03 formal 8/8 acceptance; P04 WP08; P05 WP06 |
| **V16** | Two-source clinic role & record-access confirmation | Written clinic operational + owner sign-off on role/record permissions | Clinic Operations + Qualified Dentist + Owner | P04 WP01/WP09 (`D01`); P05 WP03/WP07 (`B03`) |
| **V18** | Real clinic connectivity & shared-device measurements | Field measurements of clinic network reliability & shared-desk workflow | Clinic Operations + Owner | Production offline tuning; P04 WP08; P05 WP06 |
| **OP-02** | Written hosting/backup/KMS provider capability verification | Written provider SLA, key-management, and region/backup evidence | Owner + Security/Ops Reviewer | Production provisioning (P07) |
| **OFF-02 / OFF-05** | Offline operational runbook, eviction/recovery drills & user guidance | Verified clinic-level recovery drill & operational acceptance | Clinic Operations + Owner | Production clinic go-live |

### 2. P04 Clinical Module (`JDC-P04-PREP-001` rev 0.6 — `D07` Closed: Billing in P05, Prescriptions Excluded)
| ID | Decision Scope | Required Evidence | Decision-Maker | Blocks |
|---|---|---|---|---|
| **D01** | Clinical role/record matrix (assignment, historical read, assistant scope, minimal reception summary) | Written checklist sign-off reconciling `V16` | Owner + Qualified Dentist + Operations | P04 WP01, WP09 |
| **D02** | Medical history vocabulary (allergies, illnesses, medicines, unknown/not-asked/none states) & recorder roles | Written clinical specification | Qualified Dentist | P04 WP02 |
| **D03** | Adult/primary tooth chart notation, surfaces, finding/procedure codes, correction rules | Written clinical specification | Qualified Dentist | P04 WP03 |
| **D04** | Visit draft/finalization lifecycle, immutable correction lineage, paper-record provenance & retention | Written clinical + owner decision | Qualified Dentist + Owner | P04 WP04, WP06 |
| **D05** | X-ray/photo formats, size limits, diagnostic fidelity, access & retention rules | Written clinical + owner decision | Qualified Dentist + Owner | P04 WP07 |
| **D06** | Clinical offline scope (visit-note draft only, no historical images) & E06/`V18` boundary | Written clinical + architect + security sign-off | Owner + Architect/Security + Dentist | P04 WP08 |
| **D08** | Final P04 implementation gate (exact accepted P03 SHA, architect sign-off, explicit go) | Formal owner authorization record | Owner (+ Independent Architect) | **All P04 application code** |

### 3. P05 Billing Module (`docs/P05-PREPARATION-AND-ACCEPTANCE-PLAN.md`)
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

### 4. P06 Public Website Remaining Publication Gates
| Gate | Requirement | Required Evidence | Decision-Maker | Blocks |
|---|---|---|---|---|
| **WEB-01** | Verified clinic facts, NMC profiles, privacy notice, approved media | Completed AG-16 checklist + AT09/AT10 re-test with real media/TLS | Owner + Dentist + Privacy Adviser | Public website launch |
| **Manual AT** | Auditory screen-reader pass (Narrator/NVDA + mobile TalkBack/VoiceOver) | Completed AG-15 verification log | Owner / QA Reviewer | Full WCAG 2.2 AA claim |
| **WP08 / R9** | Live public-request → clinic reception bridge | Separate design/security approval after P03 acceptance | Owner + Architect/Security | Public-to-clinic handoff |
