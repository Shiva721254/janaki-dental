# JDC-PWA-SHELL-42 - synthetic browser verification preparation

Status: **prepared, runtime NOT RUN**. Exact intended source is post-merge develop `26b2c8e6ff1c96fb466a2e251d5c93ed15a40d23` (PR #42), subject to verified post-merge CI. This is a review-only local artifact, not a change to the repository, deployed application, or clinical functionality.

## Existing evidence and limits

- `janaki-brand-pwa-review-17936215560/source.txt`, `results.json`, `diagnostics.json`, and five `staff-shell-*.png` files provide the prior evidence format (source identity, browser, viewport, loaded logo dimensions, title/background, overflow, diagnostics, screenshots). Historical source `fb617f1cb28d5d7102953dc95930339f6ccc3bbf` was used for that older record, not today's merge. Do not copy previous PASS results into new evidence.
- `docs/JDC-BRAND-001-INTEGRATION.md` and `docs/JDC-BRAND-001-PWA-STARTUP-REMEDIATION.md` define the approved brand-only scope and exact startup correction. Existing `deploy/smoke-test-containers.sh` and `FrameworkAssetContentTypesTests.cs` check HTTP and media-type behavior, not actual browser hydration.
- Current staff shell is still P01 presentation only. The service worker remains a placeholder. This packet does not add UI workflows, navigation, backend access, new cache logic, offline storage, WP06-WP08/E06 implementation or native apps.

## Preconditions for any runtime execution

1. Reverify develop and PR #42 merge/CI evidence. Obtain the exact reviewed application source or its verified synthetic publish output. Do not use the older working checkout.
2. Use a disposable clinic test environment under the project's existing synthetic-only launch procedure, on a dedicated loopback address, with no production credentials/data/server connection. Independently record source, image/publish identity, and successful startup. No existing test or user container is to be replaced.
3. Use a previously available local Playwright/Chromium installation, no dependency download or external network access, with separate browser profile and service workers blocked. The draft harness never starts or stops the app. No user login/SW install/API request/clinical write is permitted. If prerequisites cannot be verified, stop: NOT RUN.

## Bounded automated evidence matrix

| ID | Check | Pass evidence | Current status |
|---|---|---|---|
| PWA-S01 | Actual published shell hydration | `main.brand-shell` visible, one exact heading, loading status gone; screenshot and browser version | NOT RUN |
| PWA-S02 | Static asset load | Approved logo loads with dimensions; decorative empty alt, expected background, no browser/HTTP failure | NOT RUN |
| PWA-S03 | Responsive layout | 320, 360, 375, 768, 1280 CSS px, no horizontal overflow/clipping in shell; screenshot per fresh context | NOT RUN |
| PWA-S04 | Framework startup asset | Actual fingerprinted ICU request(s) for current SDK, successful HTTP/type; if none observed mark NOT RUN rather than infer a pass | NOT RUN |
| PWA-S05 | Network boundary | Only allow listed static GET/HEAD paths on one loopback origin; any API or external request blocked and fails the run | NOT RUN |
| PWA-S06 | Manifest metadata | Existing exact manifest title/start URL/display/colors/three local icon entries remain unchanged | NOT RUN |

`verify-shell.mjs` is a draft standalone harness. Its exact source identity argument is not an independent source-to-publish proof; record that separately. It checks specified CSS viewport widths, not actual browser zoom; it deliberately blocks service workers so it does not prove installation, offline behavior, storage persistence, or recovery. It records unexpected errors rather than bypassing them. A browser startup failure can be a harness/environment issue or an application issue: investigate without broadening network permissions.

## Manual evidence still required

Record actual 200% zoom, keyboard behavior (including browser-created controls as applicable), forced colors, auditory screen reader and supported physical installed-device icon/maskable safe-area tests only when performed in the approved synthetic environment. These are currently NOT RUN. The existing public-site field gates, OFF-02/OFF-05, V16/V18 and E06 remain mandatory; no device/installation/clinical acceptance or formal WCAG conformance inferred from automated shell tests.

## Evidence reporting

- Intended source, verified publish/container identity and source provenance; browser/version, time, OS, synthetic-only isolation and explicit proof no external data/services were used.
- Record each actual PASS / FAIL / NOT RUN, evidence artifact paths, exact failure, limits, and independent review. Historical evidence is not substituted. No production, staging, deployment, merge or gate approval implied.
- P03 remains 5/8; P04/P05 held; P06 conditional; E06, WP06-WP08, V16/V18, WP06-AT-04, full WP06-AT-12, WP08/R9 and all outstanding original gates remain unchanged.
