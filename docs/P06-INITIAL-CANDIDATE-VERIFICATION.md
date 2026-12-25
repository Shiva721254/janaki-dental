# P06 initial exact-candidate verification — synthetic only

25 December 2026 | Candidate [d4b4e427309c70f4d71eb0353d85eb9c13eb61ac](https://github.com/Shiva721254/janaki-dental/commit/d4b4e427309c70f4d71eb0353d85eb9c13eb61ac) | feature/p06-public-website-synthetic.

Candidate from accepted develop `46f559dcc6d3f6fbdf040cf426e10a3935ff70ef`, 30 changed files confined to independent public project, public tests, documentation and quality gate additions. No clinic or shared clinical contract source changes. Local exact-source tests: 15/15 targeted public HTTP/fixture tests; service meaningful line coverage 12/12 (100%); 9/9 action policy tests and four reviewed immutable Node24 pins; successful compilation after ephemeral preview Data Protection correction. Hosted [CI 51825473486](https://github.com/Shiva721254/janaki-dental/actions/runs/51825473486) in progress at recording; Gitleaks/runtime policy/format/build verified passed, full integration/Docker/coverage/etc. not certified green here. Docker unavailable locally. No new implementation commit from this review.

## Browser evidence (local isolated preview, no DB enabled; not installed clinic PWA)
Real headless Chromium rendering against the exact built public preview:
- Six routes at 320, 360, 375 and 1280 px: 24/24 status 200; no horizontal overflow; measured navigation/resource transfer 5,535–7,279 bytes.
- Separate new Chromium context per route, viewport 320 × 812, cache disabled and CDP simulated 150 ms latency / 200,000 B/s (1.6 Mbps) down/up. First Tab focused skip link, all present label associations valid, named nav present, single H1 each; no horizontal overflow. These automated observations do not equal manual assistive technology or real Kathmandu-to-EU V18 evidence.

| Page | Status | Transferred bytes | Local simulated load (ms) |
|---|---:|---:|---:|
| Home | 200 | 6379 | 363 |
| Treatments | 200 | 5847 | 367 |
| Team | 200 | 5535 | 367 |
| Contact | 200 | 5774 | 373 |
| Privacy | 200 | 5918 | 358 |
| Request | 200 | 7279 | 371 |

All measured pages meet the proposed 200 KB first-load budget for this synthetic no-external-assets preview, not future real content. Initial browser timeout resolved by same-process preview/browser run, no outside access. All local preview processes stopped. Manual screen-reader, complete accessibility assessment, approved real content/contact links/NMC/prices, real public intake and actual bridge R9/WP08 remain open.

## Decision
Continue full exact-SHA CI and review actual PG18 results before technical candidate acceptance. No owner approval is inferred beyond WP01–WP07 bounded implementation. Conditional P03 remains 5/8; E06/AT-04/full AT-12 OPEN, V16/V18 and all retained operational/provider/privacy/security gates unchanged. No actual clinic bridge, real data, deployment, provider activation, P04/P05 implementation or any merge.
