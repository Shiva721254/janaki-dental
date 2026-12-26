# JDC-BRAND-001 — Owner-approved brand identity integration

Date: 2026-12-26. Owner approved Janaki Dental Brand Identity v1.0 (concept 51) and isolated website/mobile branding. Source archive SHA-256: `f5d10421cc9de1792dde68605e40649f712a40e4492e937f1550a5f98bdf8127`. Base: develop `a5ce14f75ed59bd0b466e4c734ad109a4530671a`; exact push CI `51964536280` succeeded. This is a review candidate, not deployment approval.

## Scope
- Public Razor Pages: named home link with decorative outlined wordmark, local favicon SVG/PNG, shared brand tokens, responsive logo sizing. Existing contrast colors, navigation, focus, preview notices, CSP and all request behavior remain unchanged.
- Existing Blazor staff PWA foundation: approved horizontal mark, branded loading state, manifest theme/background and 192/512 PNG icons (including dedicated maskable 512), local icon and Apple touch icon. Existing title, start URL, display mode, staff shell, service worker, API and offline behavior remain unchanged. No native iOS/Android project introduced under ADR-03.
- Both apps independently bundle exact copies of the approved runtime assets; no cross-application dependency, fonts, trackers or network resources. Only actively used digital assets committed; original print, signage, alternate and native-export assets remain in the approved archive.
- Brand colors: eucalyptus #638B7C, peach #D39A84, wordmark #557D6E, ivory #FBF7F0, sage #E2EBDF, UI action #15574E, ink #253E38. Use soft colors decoratively; preserve tested focus/text/control colors. Keep clear space, aspect ratio and original artwork. No new medical claims.

## Source assets (SHA-256)
- `02-Website/website-header.svg`: `b61a11c8484f089d3e01b649d9b22e9e3094031ef30116df475b0278f86894c7`
- `02-Website/favicon.svg`: `1dee5461f64ff1d9b66fffa7b84ead4eb1221e598a5f3c6003c411f12b33ad25`
- `02-Website/favicon-32.png`: `8059da859b3cde69d013f399190833200d44fa8ef91c6ea18b271375e0cdddd4`
- `03-Mobile-App/app-icon-light-192.png`: `634a56225afe2edb6966ec5892cad2283660e2cd3be9d991a91d58cd48f0e295`
- `03-Mobile-App/app-icon-light-512.png`: `2b053205b7ac953c25205b9cb91abfcecd5166d5fc47e75f4ce4fb5771208743`
- `03-Mobile-App/app-icon-maskable-512.png`: `783ec675fdb53bdf2157f8607d1659ba2c483145b9254241fa30e217c0749f22`
- `06-Guidelines/brand-tokens.css`: `e4d958a485a774230118fae70bef2c778b2845020a8e374e440618b0de0ffd92`

## Evidence and outstanding acceptance
- Archive integrity, SVG structure (no script/external href/event attributes), PNG dimensions, and Bash syntax checked locally. .NET runtime unavailable; local browser launch failed because Chromium executable is unavailable. No build, rendered browser, installed-PWA, WCAG or end-to-end pass claimed.
- Additive six-route logo/accessibility-name checks, four public static-asset HTTP checks and isolated container smoke checks for deployed asset paths/manifest. Existing tests and workflows retained.
- Mandatory exact-head CI and independent visual review of all six routes including 320/360/375/768/1280 CSS px, actual 200% zoom, keyboard skip/focus, dark/forced-colors and screen-reader labels; measure media/transfer and TLS against existing limits. Verify staff PWA shell/loading, installed icon/maskable safe area and supported-device behavior separately (no installation/OS persistence gate closed). Reconcile any overlapping branch before merge.
- WEB-01 owner design decision recorded only; clinic identity/rights/trademark, verified real content/media, owner/professional publication review, accessibility and performance remain open. Print/signage not production-approved.
- P03 conditional 5/8; E06 specialist decision, P03 WP06-AT-04/full WP06-AT-12, V16/V18, WP08/R9, OP-02, OFF-02/OFF-05, KMS/restore, breached-password screening, P04/P05 decisions, full manual accessibility, real media/TLS and all retained operational/security gates are unchanged. No actual clinic bridge, clinical data, provider activation, merges, DNS, production or staging deployment authorized.
