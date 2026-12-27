# V7 hosted verification result — 27 December 2026

Exact candidate `943710539b1e4da8839b42959aa6dbdc2344c608` on `review/jdc-synthetic-components-v7-20261227`.
[Hosted run 52142122261](https://github.com/Shiva721254/janaki-dental/actions/runs/52142122261), staff job 161233272302 and public-site job 161233272537 both concluded success on first hosted run. Exact checkouts and logs independently read.

## Staff proof
- Reviewed action runtime policy passed (4 immutable Node.js 24 pins). Hosted build 0 warnings/errors, all 447 assertions passed: clinic 54, mobile 109, appointments 171, clinical concept 21, billing concept 69, static render 10, cross-workspace 13.
- WebAssembly build 0 warnings/errors, temporary publish, hosted loopback startup passed; optional wasm-tools workload absent so package not fully optimized.
- 154 bounded interactive Chromium checks passed at 1280 and 320 CSS pixels: all V6 regression flows plus actual assigned fictional visit marker/review/reset/discard, mobile missed/completed workflow, schedule profile navigation/state reset, combined agenda filters, read-only chair availability and invalid opening slot, waiting-list duplicate/no auto booking/remove, billing complete/reopen/discard and failed mutation retention versus successful mutation invalidation. No local/session data or service worker registrations, external page requests or browser runtime errors observed.
- Separate strict local build 0 warnings/errors, 447 assertions; pinned analyzer 50 handwritten C#/trailing Razor trees 0 diagnostics. JS syntax and bounded AST audit (136 component and 16 public function bodies, max 10 and 7 lines, no successive outer-block same-line statements). Independent read-only clinic/mobile review no high/medium findings in bounded scope; low UX note on ordinary mobile search query persistence after profile close.

## Public-site proof
- Exact unchanged public-site source from develop e9f6483fefd9e0b4e95b987b4e522005c0352e54. Hosted temporary Staging loopback ASP.NET publish with unavailable DB, GET/HEAD-only browser requests; no form submission or external traffic.
- 153 bounded Chromium checks passed: six routes at 1280 and 320 CSS px, matching title/main heading/landmarks/lang/navigation and noindex, approved logo/brand tokens/favicon/alt attributes, no page-level horizontal overflow, Tab reveals visible skip link and activation focuses main, disabled intake and exact fictional labelled fields. No local/session data or service-worker registrations, external requests or runtime errors observed.
- Hero approved image 960 x 640, encoded body exactly 70,798 bytes, measured transfer 71,098 bytes at both viewports. Homepage initial viewport completed navigation/resource timing: 186,967 bytes at 1280 and 98,680 bytes at 320, both within 200,000-byte budget. Not a full lazy-scroll measurement or WAN/Core Web Vitals result.
- No changes to public-site assets or live website, no restricted staging deployment or live authenticated/security-header/Boekhouding continuity acceptance.

## Formal status
No merge, real data, real clinical decisions, actual invoice/payment, persistent operational record, live appointment, actual PWA/offline synchronization, live integration or deployment. Full WCAG/manual auditory screen-reader, physical device, real operational workflow, release rollback, and specialist review remain open; historical local Windows WASM task-host limitation was not bypassed.
P00/P01/P02 accepted; P03 conditional 5/8; P04/P05 held; P06 standalone conditional. E06, WP06-AT-04, full WP06-AT-12, WP07, WP08/R9, V16/V18, OFF-02/05, OP-02, WEB-01 and all other outstanding gates remain mandatory.
