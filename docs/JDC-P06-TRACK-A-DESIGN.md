# JDC-P06 Track A — restricted website design candidate

Status: review only. Baseline: develop @ 79b193194b7052d166db297601cd90bc50286624.
Owner approved Track A and ChatGPT/Codex collaboration, not a new release.

## A01–A05 design and implementation
- Proposed visual direction: restrained editorial typography, warm off-white, deep teal, generous spacing and a typographic wordmark. This is a draft identity, not an approved clinic logo.
- Homepage: clear visit and treatment links, verified-information placeholders, three content routes.
- Treatments: only existing demonstration categories; no claimed service list, clinical guidance or numbers.
- Team: no fabricated staff names, photos, qualifications or registration.
- Contact: no fabricated phone, email, street address, hours, map, or external provider.
- Request: existing synthetic form and persistence controls unchanged. Privacy: existing preview disclosures retained.
- Shared design tokens, responsive layout, visible keyboard focus and current-page navigation. Main landmark can receive skip-link focus; manual verification still required.
- No external assets, fonts, trackers or scripts. One self-hosted AI-generated illustrative dental-room image is explicitly captioned as not the actual clinic. Real clinic photography and approved logo remain deferred to WEB-01; media/TLS remeasurement remains open.

## A06 verification to complete
Exact candidate CI; six renders; mobile, tablet and desktop layout; keyboard/focus; approved contrast; request anti-forgery and disabled staging behavior; no external resources. Manual auditory screen-reader and real-media/TLS measurement still require evidence. This document does not mark checks passed.

## A07 restricted staging update
Separate owner approval after candidate review and exact CI/rehearsal. No live changes in this branch.
The existing restricted staging release remains unchanged. No real data, intake, clinical bridge, DNS or production changes.
Preserve P03 5/8 formal acceptance, E06, WP06-AT-04/full WP06-AT-12, V16/V18, WP08/R9, WEB-01, OP-02, OFF-02/OFF-05, KMS/restore, password screening, P04/P05 decisions and all clinical, security and production gates.

## WEB-01 content owner checklist
Obtain clinic-approved name/logo, rights-cleared authentic media, verified address and landmark, phone, email, hours, clinical services and indicative NPR pricing, dentist names and verified qualifications/registration, approved privacy wording, accessibility and callback policy. No real personal or health information for staging tests. Owner and appropriate professional review precede publication.

## Warm homepage refinement (2026-12-26)
Owner requested warm mixed colours and a credible, meaningful homepage. Proposed cream, peach, sage, sand, deep teal and restrained terracotta; approachable editorial headline, clear patient questions and visit information; no fabricated ratings, specialist credentials, claims of outcomes or actual clinic photos. One AI-generated concept image (1200 × 800 JPEG, 117015 bytes) is purely illustrative and captioned accordingly. It is not approved production media and must be replaced with rights-cleared authentic media or explicitly accepted by the owner after WEB-01 review. Local asset only, no external requests. Exact candidate CI, visual/keyboard review and staging approval remain required.

Prior candidate CI 51860463816 failed a rendered homepage heading assertion because inline markup interrupted the strict text-heading contract. Refinement keeps the single plain-text H1 and updates only the intended expected homepage title; all other regression assertions remain intact. Fresh CI required.

Candidate 174fb82 CI 51861801819 passed all 145 tests (14 architecture, 30 analyzer, 29 unit, 72 integration), but container smoke step 7 still asserted the former homepage heading. Correct the specific expected heading, retain the synthetic notice and all clinic assertions, and add an illustrative-caption and local-image HTTP check. Full fresh CI and visual/release verification still required.
