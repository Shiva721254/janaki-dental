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


## Second restricted staging checkpoint — request-copy release (2026-12-26)

This checkpoint supersedes the earlier technical baseline and Public UX pending row only. It is not clinical acceptance, operating permission, or production release.

- Latest verified develop: `391d5ebe924ded7491cb1f658c37adb2ee6236c9` (PRs #17 and #18 merged after exact-head CI and independent assistant reviews; post-merge CI `51870973968` successful).
- Isolated visual run `51873394193` used workflow-only review commit `1d946ebfa292b63321969a494c2f02e5605a3068`; exact application source tree `687bf30202fc48f07f88a20df5e47ec924adcf43`. Verified artifact digest `470efcc96b7c4b38b60e77196001a70342ead5856c7c28b3a3cb2413004e3d84`; 24/24 real Chromium route/viewport and keyboard checks; four full updated Request screenshots inspected. No actual browser zoom or human auditory acceptance.
- Pinned handoff run `51873458109` successful, source commit matches latest develop. Archive SHA-256 `66be4f86d235d3cd25ee3e135d6aa529318a6a87c9c90f03b72c30d9cb4d0829`, inner SHA-256 `732534e763b99b4d5684bc68ed8b39bdb07bce95bc77c52eedfa24c6ae144a83`, image ID `sha256:2f0bbc060e6101a33d208d74a883da9c7f8ed03b839ff428dc1d4aad50089318`.
- Initial helper preflight stopped before mutation because it expected a public Boekhouding 2xx/3xx; owner diagnostic confirmed the correct protected anonymous baseline was HTTP 401. Corrected helper v2 requires 401 before and after (no access change) and retained all release checks. Owner terminal evidence confirmed helper SHA-256 `12473cdd90819c225aaf0cfceccfdb56c4845c74a83bc3cbb7cd4e444fa41515`, Bash syntax, archive/config/inner checksum checks, old rollback tag `janaki-public-web:rollback-20261226-020031` retained, exact image load and only Janaki public-web recreated. Initial health connection refused during startup; retry returned JSON status ok. Helper reported successful staging update; all seven anonymous Janaki routes and health protected 401, Boekhouding anonymous HTTP 401 before/after. No Caddy or DNS changes.
- Authenticated browser follow-up directly observed all six pages load; synthetic warning and unpublished preview visible; all six HTML robots meta values `noindex,nofollow`. Refreshed Request renders “You can explore the fields using fictional values. Example requests are not saved while submission is disabled.” Submit control disabled; no request was submitted. HTTP response headers and authenticated Boekhouding landing continuity not independently reverified as of this checkpoint; HTML metadata and anonymous 401 are bounded evidence, not replacements.
- Evidence: [PR #17 post-merge rehearsal](https://github.com/Shiva721254/janaki-dental/pull/17#issuecomment-8080686427), [initial preflight stop](https://github.com/Shiva721254/janaki-dental/pull/17#issuecomment-8080724334), [successful release and authenticated follow-up](https://github.com/Shiva721254/janaki-dental/pull/17#issuecomment-8080792110).

No fresh clinical, security, production or operational acceptance. All P03/E06, P04/P05, V16/V18, manual actual zoom/auditory, WEB-01 and real media AT09/AT10, WP08/R9 and operational gates remain unresolved as recorded above.

## Third restricted staging checkpoint — practical information and service cards (2026-12-26)

This checkpoint supersedes the earlier technical baseline and deployed preview pointers only. It is not clinical acceptance, operating permission, or production release.

- Latest verified develop: `323e343280fe911d0ba44c8f4177849038882f30`, [PR #22](https://github.com/Shiva721254/janaki-dental/pull/22) merged; exact post-merge push CI [51877128927](https://github.com/Shiva721254/janaki-dental/actions/runs/51877128927) succeeded. [PR #21](https://github.com/Shiva721254/janaki-dental/pull/21) merged at `7bcf77c895c1c67fc555261e811445603c818b2a`, post-merge push CI `51876355129` succeeded. Exact PR #21 head `4d7c9702417d72225add0d62c341352a8dee0a4d` push CI `51876133346` and PR CI `51875675617`; PR #22 head `f824e2b5dc1b89f5ea4bf3030331f6bb0a9d8d0e` push CI `51876498182` and PR CI `51876503253`; all completed successfully.
- Practical opening hours, contact and six service category names sourced from the owner-directed existing clinic website, accessed 2026-12-26 (see PR #21). Displayed reference details still require WEB-01 clinic confirmation before public publication; no active telephone/email links, clinical promises or live submissions. The Home and Treatments cards use original AI-generated dental model illustrations with explicit non-clinical labeling, not patient portraits or verified treatment outcomes. Their content, rights and suitability for public publication still require approval.
- Isolated practical-information visual job [51875437803](https://github.com/Shiva721254/janaki-dental/actions/runs/51875437803) succeeded; artifact `17883029984`, SHA-256 `54669bbb1a44b75a340fbacc048ebf1e650c215015d82bcf564cab827e9615db`. Service card visual job [51876510030](https://github.com/Shiva721254/janaki-dental/actions/runs/51876510030) succeeded; workflow-only source `a5869c563c5348f16aa8c427290b17b13034943f`, app tree `6992f2eda79b7e1cb3818d47d49351737b2fedd2`; artifact `17883822755`, SHA-256 `07a87f3025ca234dc2a90f6ea8050496e6b8c1bcc86364da47b8fda245a140c0`. Visual results contain 24 Chromium route/viewport and keyboard records; emulated viewport evidence is not actual browser zoom or human auditory acceptance.
- Pinned staging rehearsal [51877141265](https://github.com/Shiva721254/janaki-dental/actions/runs/51877141265) succeeded; handoff artifact `17884222502` SHA-256 `f6e7a9facc7741d853e1ab955cf5ead82522d5f776c7efca2f828e38a2c71a9f`, inner archive SHA-256 `50afe9b2aaf5945fc91c9c56d5340789734d53355e0ab0dfb2a75f3e2727c7f5`, image ID `sha256:9cd8329ac2674c8b316362fd8f9bb22b88e1c02de7815de8a3aa90a1acdf51c3`, provenance source commit matches the merge. Owner terminal evidence confirmed script, archive, Compose and image checksum checks, preview service startup, health successful after initial retry, and successful restricted staging update. Previous image retained as rollback `janaki-public-web:rollback-20261226-022956`; protected Boekhouding anonymous HTTP 401 before and after.
- Bounded authenticated browser follow-up after refresh directly observed Home and Treatments and all six service images loaded, no horizontal overflow at inspected viewport, and disabled Request submission. The current gallery is a review checkpoint; owner-requested compact-image refinement is subsequent isolated UI work, not a basis to claim a new deployment or gate closure. Fresh authenticated response-header verification and authenticated Boekhouding continuity are still open. No real request submitted; no direct clinic or patient data use, no DNS/Caddy modification during this release.
- Evidence provenance: owner terminal screenshot and authenticated browser observations dated 2026-12-26, linked repository runs above. The screenshot and any access credentials are not embedded in this record.

No new clinical, security, production or operational acceptance. All P03/E06, P04/P05, V16/V18, manual actual zoom/auditory, WEB-01 and real media AT09/AT10, WP08/R9 and operational gates remain unresolved; the separate PR #20 accessibility work and future UI refinements are not implicitly accepted or deployed by this record.

## Fourth restricted staging checkpoint — compact cards and optimized WebP images (2026-12-26)

This review-only successor reconciles the complete historical evidence from draft [PR #19](https://github.com/Shiva721254/janaki-dental/pull/19) (head `cfbb06adc6f54121be7003400278396a3e52fef3`) onto the verified current develop baseline. PR #19 remains intact, open and unmerged; review this successor as the consolidated alternative rather than merging both. The following supersedes earlier technical baseline and deployed-preview pointers only.

### Exact technical baseline and authenticated candidate evidence

- Compact gallery [PR #23](https://github.com/Shiva721254/janaki-dental/pull/23) merged to develop at `f9f5a294c8ef8d18b230a781a7bada490d95faa5`: three columns on wider views, two on tablets and one compact horizontal card on narrow screens, six generic descriptions pending clinic review.
- Optimized illustration [PR #24](https://github.com/Shiva721254/janaki-dental/pull/24), exact head `93fda6d0f8bdd6b6d57abb0ef32cf2b9e580989e`, owner-authorized merge to develop `4f410b1335e5dcbcf079122e6eb51ee6bcb595a4`. Exact-head CI `51954612394` and `51954589691` passed. Isolated responsive/keyboard `51954670791` and actual browser zoom `51954717183` passed for their bounded checks; verified digest and representative screenshot review. These are not human auditory or complete actual 200%/400% six-route acceptance.
- Isolated authenticated TLS rehearsal [51959246530](https://github.com/Shiva721254/janaki-dental/actions/runs/51959246530) passed: six authenticated routes HTTP 200, anonymous preview and WebP assets HTTP 401, exact WebP payload 85,242 bytes vs 2,246,893-byte source atlas (96.2% reduction), no atlas requested by either gallery, preview headers and disabled intake preserved, no published application port, disposable cleanup. Transfer timing is runner-local, not a Nepal-to-EU user latency measurement.
- Post-merge quality gates [51959416692](https://github.com/Shiva721254/janaki-dental/actions/runs/51959416692) passed, including build/test and secrets scan. Exact merged-source staging rehearsal [51959441051](https://github.com/Shiva721254/janaki-dental/actions/runs/51959441051) passed; verified artifact `17915598887`. ZIP SHA-256 `9b59bc64d9589b9c109d49e8ad052f4140a32c94f095cc45bdcfc8ddbd5a8847`; contained image archive SHA-256 `d9637aee3242bdb8f6e8f00179b683d3fa2dd2295f902f76ee34e36028ca8cc2`; image ID `sha256:a802a693e87c59db370dc121122be468157081502234df4ef4c3c56eb89ad08c`. Checked archive provenance source commit and run, exact image identity and both checksums.

### Owner-run restricted STRATO release and direct authenticated browser observation

- Owner terminal screenshot on 2026-12-26 confirms script and artifact/config/inner image checksum checks, remote Bash syntax check, prior image retained as rollback `janaki-public-web:rollback-20261226-151904`, only Janaki public-web service recreated. The first health request failed during startup; retry returned JSON status ok. The internal asset check explicitly reports all six exact WebP files total 85,242 bytes. Anonymous Boekhouding baseline HTTP 401 before and after the update. The helper reports successful restricted staging update; authenticated browser/header follow-up is separately tracked. No Caddy or DNS changes. The screenshot and credentials are not embedded.
- Authenticated live browser follow-up on `https://janaki-dev.sannasoft.com/` on 2026-12-26 directly observed all six preview routes visually accessible. Homepage and Treatments each displayed six WebP assets with three columns at the inspected 1280 CSS px viewport. Actual authenticated browser-retrieved asset files total 85,242 bytes; each of six measured Git blob hashes matches its counterpart in the exact merged source tree:

| Service file | Bytes | Git blob SHA-1 |
| --- | ---: | --- |
| root-canal.webp | 14,944 | `df7a28fdcc78750476c303d2a1e7adcf0333694a` |
| oral-surgery.webp | 14,606 | `1093262ad998a059daf23cd0f5ecc19ed76abefc` |
| cosmetic-dentistry.webp | 11,446 | `cc1d28e3d0789315d36c0d26803092d619779520` |
| teeth-whitening.webp | 15,482 | `7dde25a14043ea763b2bde78107137d3ba4c5c51` |
| orthodontics.webp | 12,982 | `24fda0ec8f174fbebb5cde7a905febc2955f38ae` |
| dental-implants.webp | 15,782 | `d394d0ed844468ff048effe5ec55a2e868b67578` |

- Bounded image payload evidence is verified on live authenticated staging. No measured live WAN timing or full page cold-cache/throttled performance is claimed. Owner-run authenticated live homepage header check on 2026-12-26 returned HTTP/1.1 200 OK, Cache-Control: no-store; Content-Security-Policy: default-src 'self'; frame-ancestors 'none'; form-action 'self'; base-uri 'none'; Referrer-Policy: no-referrer; X-Content-Type-Options: nosniff; X-Frame-Options: DENY; X-Robots-Tag: noindex, nofollow. See [PR #24 header evidence](https://github.com/Shiva721254/janaki-dental/pull/24#issuecomment-8095805750). This completes the bounded authenticated homepage header follow-up only, not a fresh all-route header retest or security gate clearance. No password or screenshot embedded. Fresh authenticated Boekhouding landing continuity remains open; anonymous baseline continuity is not a substitute. The released media are synthetic, local, explicitly labeled illustrations, not approved actual clinic photography or verified treatment outcomes. No real request submitted. WEB-01 and real media/TLS AT09/AT10 remain open.

### Parallel work routing — next evidence only, no new acceptance

- Clinic owner: use Part A question 4 in `JDC-OWNER-AND-SPECIALIST-DECISION-QUESTIONNAIRES.md` and the WEB-01 table above. Confirm or correct published reference details currently in `PublishedClinicReference.cs`: Every day, 09:00–20:00; +977 9745610120; info@janakidentalkathmandu.com; Tripureswor, Kathmandu; root canal treatment, oral surgery, cosmetic dentistry, teeth whitening, orthodontic treatment and dental implants. Approve actual name/logo, exact address/landmark/map, callback/accessibility policy, source and language/rights evidence; details stay pending until signed.
- Qualified dental reviewer: Part B question 7. Approve or correct each treatment description, disclaimer, any future pricing, illustration clinical suitability and verified NMC credentials; no owner-only substitute. Privacy/legal reviewer: Part C question 7 for public privacy wording, retention and logging. Approval must precede public publication.
- Accessibility: historical focus-state PR #20 remains untouched. Proposed successor [draft PR #26](https://github.com/Shiva721254/janaki-dental/pull/26), exact head `9a63d58b9a1f439ea0b4c81d1afc0e8f30232049`, based on `4f410b13`, passed exact-head push CI `51960554441`, PR CI `51960921907`, responsive/keyboard review `51960611377` and native 200%/400% zoom review `51960725953` for their bounded checks. Review artifact inspection and explicit merge authorization remain distinct; no human auditory, full accessibility or clinical gate closure, merge or deployment inferred.
- P03 remains formally 5/8; E06 specialist decision, WP06-AT-04, full WP06-AT-12, V16/V18, D01–D06/D08 (D07 reported closed), B01–B10, P04/P05 implementation holds, WP08/R9 separate bridge review, OFF-02/OFF-05/OFF-06, OP-01/OP-02, KMS/restore and breached-password screening remain unresolved as previously recorded. Existing forms and acceptance criteria remain authoritative; technical UI completion is not clinical/operational clearance.

No new clinical, security, production or operational gate is closed. Review-only documentation, no application code, real data, real clinic/provider activation, production credentials, server modification, DNS/Caddy modification, additional merge or deployment authorized by this record.
