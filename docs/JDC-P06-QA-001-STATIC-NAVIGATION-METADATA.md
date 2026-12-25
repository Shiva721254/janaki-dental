# JDC-P06-QA-001 — Independent static navigation and metadata review

Date: 25 December 2026. Scope: source-level QA only of the merged standalone synthetic public website. No runtime execution, external destinations, real facts, implementation changes, or acceptance decision.

## Exact inputs

- Read-only review of `develop` at `1fd998ac9f452a8f62bf4dec885b36a3c4606958`; reverified unchanged before branching. Push workflows 51834317295 and 51835306084 both returned completed/success.
- Source: `src/Janaki.Public.Web/Pages/` six public pages and shared layout, `wwwroot/css/site.css`, `tests/Janaki.Integration.Tests/PublicWebsitePreviewTests.cs`, and `docs/P06-SYNTHETIC-PUBLIC-REQUEST-BOUNDARY.md`.
- Canonical [JDC-P06-PLAN-001](https://github.com/Shiva721254/janaki-dental/blob/2410bcd19a0c6ea29afe1a1651244738e06d7650/docs/P06-PUBLIC-WEBSITE-IMPLEMENTATION-PLAN.md), particularly AT01/AT03/AT10/AT11 and R33.
- Method: fetched exact-SHA files through GitHub, programmatically counted page title assignments, literal H1 elements, Razor asp-page destinations, literal external href/src values, description metadata and structured-data markers, and compared the route list with the existing HTTP test cases. These are bounded source observations, not rendered DOM or browser results.

## Static observations

| Page | Title assignment | Literal H1 count | Page-local asp-page references |
|---|---|---:|---:|
| Home (/Index, HTTP /) | Home | 1 | 6 |
| /Treatments | Treatments | 1 | 1 |
| /Team | Team | 1 | 0 |
| /Contact | Contact | 1 | 1 |
| /Privacy | Privacy | 1 | 0 |
| /Request | Request a visit | 1 | 3 |

Shared layout has six page references (brand, four navigation items, privacy). All 17 literal asp-page reference occurrences map to the six reviewed pages; zero unknown targets. Six distinct title assignments, six single-H1 source pages; shared layout has document language en, main and skip link, preview notice, and common robots metadata. Zero literal http(s), tel or mailto destinations in the seven reviewed templates. This does not establish a runtime network audit or actual route traversal.

The HTTP test source has six corresponding route cases for OK response, synthetic notice, noindex response header, and skip-link text. It does not assert every navigation destination, title uniqueness, heading count, or description uniqueness in those cases. The existing suite also includes synthetic form outcomes; its CI success is not a substitute for missing assertions or independent browser verification.

## Findings and proposed non-blocking follow-ups

| ID | Observation and disposition | Future bounded verification (not executed) |
|---|---|---|
| Q01 (AT01) | Static route graph is consistent. Rendered link traversal and semantic heading assertions are not established by this static check. | Assert each expected internal destination through rendered test-host HTML and one H1, distinct titles, and correct main/skip target for each route. |
| Q02 (AT03 / WEB-01) | Contact template intentionally displays placeholders. Absence of live tel/mailto/map destinations is consistent with the preview boundary; it is not evidence that safe synthetic link-target assertions or approved real contacts passed. | Under separate authorization add fixture-only assertions when defined; recheck approved destinations without activating them before publication. |
| Q03 (AT10 / R33) | All pages use one shared description string; no distinct per-page descriptions appear in the reviewed templates. Unique titles alone do not satisfy the proposed unique-title/meta requirement. No structured-data markers appeared in the seven reviewed templates. Structured factual metadata is deliberately withheld pending WEB-01. | Retain preview noindex/nofollow; if authorized, add page-specific synthetic descriptions and rendered metadata assertions. Validate structured data only against approved scope and never fabricate clinic facts. Sitemap/actual publication remain outside this review. |
| Q04 (AT11) | Current six-route integration test covers key preview markers but does not independently cover Q01–Q03. | Keep every existing assertion and quality gate; propose additive tests only, with separate approval for implementation and exact-head test evidence. |

The observations support conditional synthetic readiness only; no new formal acceptance, WCAG compliance, real content accuracy, launch readiness or gate closure is claimed. No code change is requested automatically.

## Parallel ownership and gate protection

- AG-18–AG-21 are assigned to Antigravity; this document does not modify their readiness document, checklist, questionnaire or manual AT forms.
- Draft PR #9 already owns PROJECT_STATE.md reconciliation (head 925abce75946f7578c45f51baadac2475b455197; push 51835313795 and PR 51835330538 returned completed/success). Avoid duplicate state edits; this review leaves PROJECT_STATE.md untouched and does not approve PR #9.
- P03 formal acceptance remains 5/8; E06, P03 WP06-AT-04/full WP06-AT-12, V16/V18, OP-02, OFF-02 (installed-PWA persistence), OFF-05 (OS reboot), manual AT, WEB-01, real media/TLS, WP08/R9, and all other original gates remain open or held as before. P04/P05 implementation remains held.
- No production code, provider activation, real patient data, outreach, clinic bridge, merge, or deployment authorized or performed; no new PR is implied. Review record only.
