# Janaki Dental Clinic — `JDC-AG-PARALLEL-001` Consolidated Preparation (`AG-01`–`AG-08`)

- **Date:** 25 December 2026 | **Authorization:** Owner-approved `JDC-AG-PARALLEL-001` (`AG-01`–`AG-08`, read-only assessment, documentation, and planning only)
- **Verified Unified P03 Baseline:** `feature/p03-patients-catalogue-appointments-offline` @ `a9b4d4eb39fa95f3c83b2c27d2ef64377011417f` · CI `51815445472` (**PASSED**)
- **Formal P03 Acceptance:** **5/8** (`WP01`–`WP05` accepted; `WP06`–`WP08` candidate; `E06` held)
- **Standards & Architecture:** `SS-STD-001 v1.0`, `JDC-ARCH-001 Rev 1.0` (`ADR-01`–`ADR-12`), `JDC-REV-011`, `JDC-REV-012`, `JDC-CI-001`
- **Parallel Review References (Not Modified or Duplicated):**
  - E06 Rev 3 & specialist intake: `review/p03-e06-rev3-documentation-remediation` @ `a31a20224db0229907d82c40a75679c5a16122d6`, `review/p03-e06-rev3-verification` @ `73640a0b515e0a25c68169393edbe81ac6231782`
  - P04 preparation: `review/p04-preparation-20261225` @ `474f39bf03c69ca4330aa4f45cdb8cec62170e2a` (`docs/P04-PREPARATION-AND-ACCEPTANCE-PLAN.md`)
  - P05 preparation: `review/p05-preparation-20261225` @ `cf1562ff645f5e61d9da1ce53194c704d7f67fd4` (`docs/P05-PREPARATION-AND-ACCEPTANCE-PLAN.md`)

---

## `AG-01` — P03 Acceptance Evidence Reconciliation
- **Verified Green (`51815445472` on `a9b4d4eb`):**
  - `E01`–`E05` & `E08`: **Verified** (`413/413` .NET tests: `20` Analyzer, `12` Architecture, `208` Unit, `173` PG18 Integration; `47/47` offline browser gate incl. `18` real Chromium security tests; `1/1` required live PG18+HTTPS+Blazor WASM E2E; `9/9` migration parity; module coverage: Access `96.41%`, Patients `94.51%`, Catalogue `88.61%`, Appointments `97.54%`; `0` warnings/errors; `0` NuGet vulnerabilities; Gitleaks & Docker/Compose PG18 green).
  - `E07`: **Scoped Pass** (automated responsive/contrast/keyboard/workflow checks + owner-reported 5 manual checks, Windows Narrator, and 6 supplemental NVDA observations on unchanged application source `933bf9a3` / `a9b4d4eb`).
  - `E06`: **PARTIAL (On Hold)** — encrypted persistence, 7-day purge, 5-failure lockout, evicted-partition `recovery_key_required`, and server candidate ledgers (`0004`–`0007`) pass; `WP06-AT-04` and post-lockout `WP06-AT-12` remain open pending qualified human cryptographic/security sign-off on Rev 3 (`a31a202`, intake `73640a0`).
- **Closure Gate:** No `develop` merge or full P03 acceptance claim without either (a) qualified specialist approval + authorized synthetic E06 validation, or (b) explicit owner conditional milestone disposition keeping `E06` (`AT-04`, full `AT-12`) open.

## `AG-02` — Accessibility Evidence & Remaining Validation Gaps
- **Evidenced:** Automated 375×812 & 1280×800 overflow checks, `>= 44px` touch targets, `<label for>` associations, skip link, landmarks, keyboard focusability, `>= 4.5:1` computed contrast, plus owner-reported Narrator and 6 NVDA checks.
- **Explicit Gaps (No WCAG Conformance Certification Claimed):**
  - Exact browser/NVDA versions and verbatim spoken strings were not recorded.
  - VoiceOver (macOS/iOS) and Android TalkBack have not been tested.
  - All future P04/P05/P06 UI views require fresh automated + manual accessibility evidence.

## `AG-03` — `SS-STD-001 v1.0` Engineering Compliance Assessment
- **Verified Compliant:**
  - `<= 10` physical implementation lines enforced in CI for C# (Roslyn `SS001`/`SS002`, `0` errors) and JS (Acorn ESTree checker: `28` files, `974` functions, `0` violations).
  - Strict closed-module boundaries (`Janaki.Architecture.Tests` `12/12`), `Janaki.Contracts`-only cross-module ports, `async Task` + `CancellationToken`, `Cache-Control: no-store`, exact-decimal currency/versions, `JDC-CI-001` Node 24 action pinning (review deadline `2027-03-25`).
- **Tracked Exceptions / Non-Blocking Items:**
  - Legacy `proofs/p00-offline-proof/` C# proof server (outside solution) has 9 pre-existing analyzer errors.
  - `.gitleaksignore` carries two owner-approved historical false-positive fingerprints on `6e5db9b` only.

## `AG-04` — P04 Clinical Module Architecture & Planning Alignment
- **Authoritative Prep Reference:** Reconciles with ChatGPT's `review/p04-preparation-20261225` @ `474f39bf` (`docs/P04-PREPARATION-AND-ACCEPTANCE-PLAN.md`).
- **Core Boundaries (`JDC-ARCH-001` R10–R13, R20, R23):**
  - Closed module `Janaki.Modules.Clinical` owning PostgreSQL schema `clinical`, communicating with `Patients`/`Appointments`/`Catalogue`/`Access` exclusively via `Janaki.Contracts`.
  - Immutable append-only clinical corrections (no silent overwrite of signed encounters/diagnoses).
  - Separate `clinical_key` offline partition (`ADR-09`) restricted strictly to clinical roles; zero clinical payload exposure to Receptionist, Administrator, or Owner.
  - Private object storage (`ADR-06`) via `IClinicalImageStoragePort` with authorized streaming, `Cache-Control: no-store`, UUID-only `access.activity` audit, and zero offline caching of old images.
- **Work Packages (Pending Owner Authorization & `V16`):** `P04-WP01` (contracts, `clinical` schema, immutable amendment domain) → `P04-WP02` (encounter/chart/medical-history services, PG18 & RBAC tests) → `P04-WP03` (private imaging storage port, validation & audited streaming) → `P04-WP04` (Blazor clinical UI, `clinical_key` offline partition & live E2E).

## `AG-05` — P05 Billing Module Requirements & Planning Alignment
- **Authoritative Prep Reference:** Reconciles with ChatGPT's `review/p05-preparation-20261225` @ `cf1562ff` (`docs/P05-PREPARATION-AND-ACCEPTANCE-PLAN.md`).
- **Core Boundaries (`JDC-ARCH-001` R14, R22):**
  - Closed module `Janaki.Modules.Billing` owning PostgreSQL schema `billing`, using `IClinicTransactionScope`, gap-safe server invoice numbering, `NUMERIC(12,2)` exact NPR decimals, price snapshots from `Catalogue`, immutable credit notes/reversals, manual/static QR payment recording (no online payment processor in v1), and zero clinical notes/diagnoses in billing tables or receipts.
  - Automated encrypted backup/export + repeatable PostgreSQL 18 restore verification.
- **Work Packages (Pending Owner Authorization):** `P05-WP01` (contracts, `billing` schema, exact-decimal & reversal domain) → `P05-WP02` (billing/payment/reconciliation services, PG18 concurrency & idempotency tests) → `P05-WP03` (Blazor billing/receipt UI & a11y) → `P05-WP04` (encrypted backup/export & PG18 restore drill).

## `AG-06` — Operational Readiness & Retained Obligations (All Explicitly Open)
| Obligation | Status | Required Evidence |
| --- | --- | --- |
| **`V16`** | **OPEN** | 2-source clinic staff role permission confirmation (governs P04 clinical assistant boundaries). |
| **`V18`** | **OPEN** | Real Kathmandu–EU latency/outage and shared-device measurements (governs `[12h, 7d]` offline unlock window). |
| **`OP-02`** | **OPEN** | Written hosting/provider capability verification (EU VPS, Managed PG18 guarantees, private object storage, second immutable EU backup provider per `ADR-11`). |
| **`OFF-02` / `OFF-05`** | **OPEN** | Installed-PWA storage persistence and physical OS reboot / power-loss durability on target clinic hardware. |
| **Production Key Management & Recovery** | **OPEN** | Approved KMS/HSM for Data Protection, `ES256` receipt keys, recovery escrow, and tested restore drills. |
| **Breached-Password Screening** | **OPEN** | Local breached-password check on password set/change prior to P07 pilot. |

## `AG-07` — Technical Debt & Maintainability Assessment
- **Core Codebase Health:** High (`88.6%`–`97.5%` module coverage, `0` warnings, `0` C#/JS 10-line violations, clean architecture tests).
- **Tracked Debt Backlog:**
  1. Remediate or formally archive `proofs/p00-offline-proof/` C# proof server (9 pre-existing analyzer errors outside main solution).
  2. Split `wp08LiveApplicationE2e.mjs` umbrella test (`1/1`) into named TAP subtests for clearer CI failure diagnostics while preserving the fail-closed gate.
  3. Consolidate legacy top summary table in `docs/P03-WP06-OFFLINE-ACCEPTANCE-MATRIX.md` once E06 is dispositioned.
  4. Schedule quarterly `JDC-CI-001` action-runtime lock review before `2027-03-25`.

## `AG-08` — Remaining Project Roadmap, Dependencies & Recommended Execution Sequence
1. **Immediate Unblocked Track — P06 Public Website (`Janaki.Public.Web`):** Explicitly permitted early per `docs/ROADMAP.md` (separate Razor Pages app & DB, zero clinic API/clinical data access, zero dependency on E06/`V16`/`V18`). Can begin planning & implementation immediately upon owner authorization.
2. **E06 Specialist Gate (Parallel, On Hold):** Submit `docs/P03-E06-SPECIALIST-REVIEW-INTAKE.md` (`73640a0`) for qualified human cryptographic review of Rev 3 (`a31a202`); keep E06 held until dispositioned.
3. **P03 Milestone Disposition:** Owner decides between holding `develop` merge for E06 specialist review vs. recording an explicit conditional P03 milestone on `a9b4d4eb` with `E06` (`AT-04`, full `AT-12`) open.
4. **P04 Clinical Module:** Authorize after `V16` role confirmation and review of `docs/P04-PREPARATION-AND-ACCEPTANCE-PLAN.md` (`474f39bf`).
5. **P05 Billing & Backup/Restore:** Authorize after review of `docs/P05-PREPARATION-AND-ACCEPTANCE-PLAN.md` (`cf1562ff`).
6. **P07 Pilot, Security Review & Release:** Close `V18`, `OP-02`, `OFF-02`, `OFF-05`, production KMS/HSM & restore drills, breached-password screening, and obtain explicit owner production release approval.

---

## Decisions Requiring Separate Owner Authorization
1. **P06 Public Website Authorization:** Approve authoring `docs/P06-IMPLEMENTATION-PLAN.md` (and subsequent isolated implementation) as the immediate zero-blocker parallel track.
2. **P03 Conditional Milestone vs. Hold:** Decide whether to keep `a9b4d4eb` off `develop` until E06 specialist review completes or record a formal conditional P03 milestone with E06 explicitly open.
3. **P04 / P05 Implementation Authorization:** Provide `V16` 2-source confirmation and separately authorize P04 (`474f39bf`) and P05 (`cf1562ff`) implementation phases.
