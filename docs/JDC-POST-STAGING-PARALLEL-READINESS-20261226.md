# JDC post-staging parallel readiness checkpoint

Date: 2026-12-26. Status: review-only work record; not clinical acceptance, operating authorization, or production release permission.

## Verified baseline and scope

- Develop: `ca98605fb68ac1f3d724ffc691006f0a6afad098`, PR #13 merged, post-merge CI `51865595370` successful.
- PR #13 head `667c0d7a9521f1d8fdc76d78cdc83d1bb287c1c4`; push CI `51864970438`, PR CI `51864975080` successful. Exact application tree `90533c712f61916586df7a34285bd84c5219ee63`; browser evidence run `51864991521`: 24/24 bounded Chromium route/viewport checks, keyboard sequence, date focus and disabled request. These are not human auditory or actual zoom acceptance.
- PRs #14–16: readiness documentation merged at earlier baseline `10b511fe0b96db9de2e304be52b077d989a44e2d`; CI `51863685885` successful.
- Restricted staging handoff run `51865436067`. Owner terminal evidence 2026-12-26 records archive, Compose and image checksum OK, only preview service recreated, health successful after initial startup retry, internal homepage and disabled request checks passed, and anonymous HTTPS 401. Rollback image retained as `janaki-public-web:rollback-20261226-011625`.
- Deployed image ID `sha256:d01ebcf1c5ea7e98b5a7958bbcaa2f4a75d53de4d957bc31e119f5852a0300f5`. Handoff archive SHA-256 `cd32938e140cf901c22bbf0d6cac54038529d8931ddaf823169540fdf050a5ed`; contained image archive SHA-256 `a6e06f78515ad13a14fa4d7f933ed34aa15023c65a51d4cd1547163364246fa0`.
- Evidence pointer: [PR #13 release record](https://github.com/Shiva721254/janaki-dental/pull/13#issuecomment-8079946251). Authenticated six preview routes and existing Boekhouding landing page observed loaded following release. This is limited continuity evidence, not exhaustive service acceptance.
- Current read-only visual follow-up: homepage illustrative image loaded (1200 × 800 natural pixels; 399 CSS px displayed) at observed viewport 886 × 901; document scroll width 871 CSS px. No overflow observed in this viewport. Cold-cache or throttled performance not measured.
- Restricted preview only at https://janaki-dev.sannasoft.com/. No new deployment, DNS/Caddy modification, clinic bridge, actual request submission, public indexing, provider activation or production permission in this checkpoint.

## Parallel work routing (existing forms remain authoritative)

| Workstream | Next evidence / responsible role | State |
| --- | --- | --- |
| Public UX | Review-only PR #17 for accurate disabled/available synthetic copy and regression checks. CI and fresh review separately. | Pending |
| Accessibility | Actual human desktop/mobile auditory checks and actual browser zoom; use existing manual forms and supplement below. | NOT RUN |
| P03/E06 | Qualified independent cryptography review of Rev 3, then separate owner implementation authorization, WP06-AT-04 and full WP06-AT-12 evidence before separate formal acceptance. | P03 formally 5/8; E06 open |
| P04 | Existing D01–D06 decision-specific evidence, V16, and D08 architecture/owner authorization. Earlier consultation is reported, not sufficient decision evidence. D07 alone closed. | 1/8 decision gates closed; implementation held |
| P05 | Use existing B01–B10 specialist worksheet with qualified finance, operations, legal and clinical roles as applicable. B10 separate authorization after prerequisites. | Open; implementation held |
| Offline/V18 | Actual installed workstation/browser and Kathmandu clinic connectivity evidence with synthetic records only. | Open |
| Operational OP-01/02 | Owner and independent backup key custodian; written provider guarantees and separately verified recovery/security evidence. | Open |
| WEB-01 and real media AT09/AT10 | Clinic-approved factual content, consent/rights, privacy, and performance evidence. | Open |
| WP08/R9 | Separate bridge review and explicit authorization; no live clinic integration. | Held |

References: `JDC-OWNER-AND-SPECIALIST-DECISION-QUESTIONNAIRES.md`, `JDC-P05-SPECIALIST-EVIDENCE-WORKSHEET.md`, `JDC-V18-FIELD-EVIDENCE-FORM.md`, `P04-D01-V16-SPECIALIST-EVIDENCE-FORM.md`, `JDC-MANUAL-ACCESSIBILITY-EVIDENCE-FORMS.md`. These are in this directory. Do not substitute this routing table for their acceptance criteria.

## Decision evidence routing supplement

Record the qualified reviewer/function, consultation date, exact decision and rationale, reference to contemporaneous signed evidence, unresolved points, and scope for each existing decision. Owner-reported consultation alone is not qualified sign-off. Do not ask the owner to answer on a specialist's behalf.

| Existing decision | Evidence routed to the responsible function | Outcome/reference |
| --- | --- | --- |
| D01 | Two qualified sources as specified in the existing plan; V16 permissions | Pending |
| D02 | Qualified clinical history terminology and role decision | Pending |
| D03 | Qualified tooth-chart decision | Pending |
| D04 | Visit finalization, corrections, paper provenance and retention decision | Pending |
| D05 | Clinical imaging fidelity, access and retention decision | Pending |
| D06 | Offline draft boundary and prerequisite evidence | Pending |
| D08 | P03 accepted, independent architecture review, separate owner authorization | Pending |

## Manual verification supplement (no results claimed)

Use exact candidate/release identity, reviewer, date, operating system, browser/AT versions and evidence pointers per existing form. Record pass/fail/not run for every item, not aggregate assumptions.

- Desktop and mobile real auditory review: six routes; heading/landmark navigation, skip link and main focus, meaningful labels/current page, reading/focus sequence, appropriate image description, no trap, Request field values/date subfields, disabled button and notice. Use private approved access; do not submit on staging. Mobile uses existing approved private test setup, not an exposed test service.
- Actual browser zoom (not viewport emulation): from 1280 CSS px at 100%, check actual 200% and 400% across all six routes; record effective viewport (approximately 640 and 320 CSS px respectively), clipping, horizontal overflow, controls and content loss. Reset zoom afterwards. No accessibility conformance claim from the bounded visual checks.
- OFF-02: actual installed Chrome/Edge storage persistence/eviction evidence and warning behavior per plan. OFF-05: actual OS reboot on synthetic outbox. OFF-06: actual V18 link plus realistic seven-day synthetic dataset and today's clinic-PC schedule timing against the existing two-second criterion. Record exact device, versions, conditions, measured results, and evidence. No simulation substituted for field acceptance.
- OP-02: obtain written guarantees for PostgreSQL 18, btree_gist, at-rest protection, EU storage and minute PITR; evidence of private S3 storage, independent EU immutable backup, production KMS/restore and breached-password screening. No provider or compliance claim until evidence reviewed.

## WEB-01 owner-content readiness

Record approved text/asset revision, source, permission/evidence, approver, date, status, approved language and publication scope. Unknown stays placeholder; no fabricated trust claims.

| Item | Required evidence | Status |
| --- | --- | --- |
| Identity and location | Approved display name/logo, address, landmark/map link | Pending |
| Practical contact | Approved phone/email/hours and accessibility/callback policy | Pending |
| Treatment and team | Qualified dental review of wording/disclaimer; verified credentials/NMC registration; approved pricing or omit | Pending |
| Images | Authentic rights-cleared materials or explicit approval of labeled AI concept, usage rights, consent, alt/caption and metadata review; no patient images in staging | Pending |
| Privacy | Qualified review of public privacy/legal wording and retention; distinguish app analytics from infrastructure logging | Pending |
| Media and performance | Approved actual media and AT09/AT10 execution under documented conditions | Pending |

No new gate closure. No additional clinical implementation, production credentials, real patient data, actual clinic connection or production release authorized.
