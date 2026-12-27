# V10 public website - cross-engine Request keyboard and responsive regression

This is a read-only review of the public website source at the verified develop checkpoint. It does not modify the public website or perform integration, deployment or staging acceptance. The V10 source extends the exact verified V9 proof, intended for a temporary GitHub-hosted runner in Staging environment, loopback only, with the synthetic data source unavailable. V10 hosted execution is pending at this source-review checkpoint.

## Exact source evidence

- Repository: Shiva721254/janaki-dental.
- Develop checkpoint: e9f6483fefd9e0b4e95b987b4e522005c0352e54.
- Previous PR 41 baseline: b33827ac76cd966f55fcf8851356e63b7e48acd3. GitHub compare reports develop ahead, 96 changed paths, none under src/Janaki.Public.Web/.
- Exact develop source inspected: Program.cs, Infrastructure/PublicPersistence.cs, project file, shared layout/service cards, six page templates, Request page model, brand-tokens.css, site.css, hero and brand SVG assets.
- Hero Git blob: 2e7a969fbc8099396e3c7633af4b7ab65eee552b; fetched bytes decoded from source: 70,798; JPEG frame dimensions: 960 × 640. Header logo Git blob: bea702ab67be5658cc92637e54e9fea4cac4dfd7.
- PublicPersistence permits a synthetic repository only in Development or Testing with a local public database role, not Staging. Program applies no-store, noindex, nosniff, no-referrer and a self-only content policy. These source observations do not constitute an independent staging HTTP-header check.
- No changes to public production assets are authorized or performed; preserving exact verified source avoids an unnecessary branding revision.

## Browser proof

The exported verifyPublicSite(client, api) uses the existing CDP browser harness. That harness must block any non-loopback origin and any public request method other than GET/HEAD; cache disabled and a disposable Chromium profile are required. No form submission, actual patient information, API calls or external page requests are made. The core proof covers six routes (/, /Treatments, /Team, /Contact, /Request, /Privacy) at actual 1280 and 320 CSS-pixel viewport widths.

For each route, verify:

- Exact URL navigation completion, English document language, exact title, one matching visible main heading, main landmark, preview notice, labelled nav/current-page semantics and noindex.
- Approved loaded named header logo, seven brand/UI tokens, alt attributes on all images, approved favicon reference.
- No document horizontal overflow; actual Tab to a visibly focused skip link, then pointer activation of the keyboard-focused skip link and focus on main.
- V8 adds unique nonempty element IDs, no positive tabindex, named navigation links and bounded main heading-order checks. Each route is then independently loaded with a fixed synthetic query, and actual CDP keyboard events check Tab to skip link, Tab to the named home brand link, Shift+Tab back to skip, Enter activation to focus main, and Tab to the first eligible main/footer control with visible, in-viewport focus. No direct focus injection, form submission, or browser storage modifications are used by these checks.
- Additional checks: six decorative service cards paired with headings on homepage and treatment page, approved hero caption/alt/dimensions/high priority, exact encoded hero byte size and bounded network transfer; disabled request submission with four labelled, required controls, bounded native date input and exact fictional select values.
- No browser local/session storage or service-worker registrations. Existing shared harness also checks external requests and runtime errors.

The hero resource timing must measure precisely 70,798 encoded body bytes and 70,798–80,000 bytes including transfer overhead with disabled cache. Homepage measured initial viewport transfer is checked against 200,000 bytes and logged; it is a snapshot of completed browser navigation/resource timing entries before skip activation, not a fully scrolled lazy-loaded asset budget, a mobile throughput benchmark, or Lighthouse/Core Web Vitals. The browser proof does not claim full WCAG/keyboard coverage, visual or physical-device acceptance, complete image loading below the fold, confirmed clinic information, restricted upstream authentication/unauthenticated behavior, real request workflow or any formal public work-package acceptance.

### V9 Chromium Request traversal

Retain all 249 V8 checks. After the Request-page keyboard skip-link check at each existing 1280 and 320 CSS-pixel viewport, use bounded actual Tab events to reach the treatment select, native preferred-date input, fictional contact select, request-type select and preview privacy link. Require meaningful visible, in-viewport focus on each. Check that the disabled submit control remains disabled and that all four fictional field values are unchanged. No input, Enter on the form, or submission is performed. Expected V9 Chromium total: 261 checks.

### V9 optional Firefox cross-engine proof

If preinstalled Firefox and geckodriver are on the hosted runner PATH, execute the standalone Node-core WebDriver proof using a temporary geckodriver-managed Firefox profile. No dependency installation. It binds geckodriver to localhost and a read-only HTTP proxy to an ephemeral loopback port. The proxy allows only GET/HEAD to the fixed isolated app origin at 127.0.0.1:18744 and forwards to that constant host/port; all non-app requests and CONNECT/upgrade tunnels are refused. Each tested navigation must pass through the proxy. The temporary browser uses the proxy for local and external HTTP/HTTPS, with DNS prefetch, speculative networking and WebRTC disabled. Browser background proxy attempts, if any, are counted as blocked and are not attributed to page traffic. The proof does not monitor every OS-level packet or assert zero background attempts.

The six routes run at requested 1280 and 480 window widths, requiring actual observed CSS viewport widths within 1200–1300 and 450–600 respectively; actual widths are logged. This different narrow range avoids unsupported Firefox minimum-window assumptions and is not a Firefox 320px claim. Checks cover exact navigation, visible main heading, title/lang, preview notice, labelled active navigation/noindex, document overflow, loaded named logo and alternative text, actual Tab→skip, Enter→main, next Tab into visible main/footer control, homepage hero dimensions/text, disabled labelled form, local/session storage and read-only proxy enforcement. Expected Firefox total if available: 129 checks.

If either executable is unavailable, emit explicit SKIP and leave second-engine testing pending. Do not fetch/install it. If both are present but the verification fails, the result must be reported as a failing proof, not treated as an environment skip.

### V10 Firefox Request traversal and two-engine horizontal control bounds

Retain all 261 V9 Chromium proof checks and all 129 V9 Firefox proof checks. At both actual bounded Firefox viewport widths, continue from the actual keyboard skip sequence with bounded Tab events to the treatment select, native preferred-date input, fictional contact select, request-type select and preview privacy link. Require visible focus with positive outline width, intersecting the vertical viewport and fully contained horizontally. Allow at most 12 Tab events per target to accommodate browser-native date input segments. Verify all four fictional field values remain unchanged and submit remains disabled. No focus injection, input, form activation, submission or storage modification is used.

At each existing Request viewport in both engines, verify the four input/select controls and disabled submit button have nonzero layout widths and remain horizontally contained within the actual viewport (one CSS-pixel tolerance). This is a bounded responsive check, not an actual browser zoom measurement. Expected V10 totals: Chromium 263 (+2), Firefox 143 (+14), combined 406 public assertions if both run successfully. These are source-derived expectations, not V10 test results.

## Isolated hosted invocation

Restore and publish the exact public project from the V10 candidate's unchanged develop ancestry, resolving the repository's existing package versions. Example temporary runner command after publish:

    ASPNETCORE_ENVIRONMENT=Staging DOTNET_ENVIRONMENT=Staging ASPNETCORE_URLS=http://127.0.0.1:18744 PublicSynthetic__ConnectionString='' dotnet "$RUNNER_TEMP/jdc-v10-public-site/Janaki.Public.Web.dll" --contentRoot "$RUNNER_TEMP/jdc-v10-public-site"

Wait for GET http://127.0.0.1:18744/health. Use `JDC_PUBLIC_PROOF=1 node Checks/verify-wasm-browser.mjs` for the common Chromium harness. While the isolated server remains running, use:

    if command -v firefox >/dev/null && command -v geckodriver >/dev/null; then
      JDC_FIREFOX_BIN="$(command -v firefox)" timeout 150s node Checks/public-firefox-checks.mjs
    else
      echo 'SKIP Firefox: firefox/geckodriver unavailable on runner'
    fi

Terminate the transient server afterward. Do not copy deployment configuration or use any real environment credentials. Report exact run evidence only after hosted checks complete.

## Verification status - V9 baseline and V10 pending hosted run

The exact V8 candidate 89d96d95138d515286ec560b390bbae437188766 passed 249 Chromium public checks in CI 52150275659 (public job 161259338677). V8 hero encoded body 70,798, transfer 71,098; observed initial homepage viewport transfer 186,967 bytes desktop and 98,680 bytes narrow. This is prior-baseline evidence, not V9 execution.

Both V9 browser modules pass Node syntax and AST method-length audits (Chromium 24 function bodies, maximum 9 physical lines; Firefox 37 bodies, maximum 9; no packed adjacent statements). Local geckodriver was unavailable on PATH; no new dependencies or external network access were attempted. The initial V9 hosted public job 161264096124 passed 261 Chromium checks; Firefox reached geckodriver startup but session creation exceeded its initial 20-second request bound, so no Firefox browser assertions completed. The retry retains the same proof checks and proxy isolation, extends only session creation to 55 seconds, exposes geckodriver informational diagnostics, sets temporary blank-startup/background preferences and terminates the owned driver process group on cleanup. The exact V9 retry commit 86dd5b15150814aabdde9cbc335957c82d57cf4d passed in hosted run 52152182348 (public job 161265430178): Chromium 261 and Firefox 129. Observed Firefox 162.0 viewport widths were 1280x814 and 500x814. Proxy evidence recorded 83 app GET/HEAD and 65 blocked non-app attempts (which include background attempts and are not attributable to page traffic); no non-read-only app requests were attempted. V10 retains the retry startup/proxy procedure unchanged. Screen-reader/assistive-technology, actual browser zoom, security-header and restricted authentication validations remain outstanding. Formal P06 acceptance and all outstanding gates remain unchanged, including WP06-AT-04, full WP06-AT-12, WP08/R9, V16/V18 and specialist review.
V10 source validation: both revised modules passed Node syntax checks and the AST physical method-length audit (Chromium 24 function bodies, maximum 9 lines; Firefox 40 bodies, maximum 9; no packed adjacent statements). Local Firefox and geckodriver were not available on PATH, so no local V10 second-engine execution is claimed and no installation was attempted. Hosted V10 results must be recorded separately after actual execution.
