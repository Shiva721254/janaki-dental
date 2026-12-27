# Synthetic UI prototype verification checkpoint — 27 December 2026

Scope: independent review artifacts only. Develop baseline `e9f6483fefd9e0b4e95b987b4e522005c0352e54`; inherited CI `52111781676` 4/4 passed. This CI does not test the new prototypes.

## Evidence

| File | Local SHA-256 |
|---|---|
| index.html | 51FA9BF214B6775C859B5597BF1AE2526734522E699993ED1568CC47E6690331 |
| clinic-desktop.html | C0B7EF46C797066E3510B222B5271A17C499523637CB6A2B84A7DA33C980D876 |
| clinic-mobile.html | 532E5E6D645FF12027F8CF3EA0FED273378666894373DEB1601F028621DD1FAC |
| PROTOTYPE-REVIEW.md | 55FD0C16596815D4704C9F732B4043CF2BA5F47E60307C57614E87BDFDBF5D8F |

These are local byte hashes. GitHub contents were read back and matched local text after trailing whitespace normalization; not a claim of exact byte identity between local and GitHub files.

Independent coordinator checks, Node v25.6.0:
- Both inline scripts compile in Node VM: PASS.
- Unique static HTML IDs on both prototypes: PASS (static markup only).
- CSP contains connect-src none and form-action none: PASS.
- Source scan for common networking/persistent storage APIs (fetch, XMLHttpRequest, WebSocket, localStorage, sessionStorage, indexedDB): no matches in either script. This is bounded static evidence, not a penetration test or actual network trace.
- Same four fictional patient identities and catalogue amounts; different explicitly independent schedule scenarios. No synchronization is implemented.

Author-side checks (reported by respective implementation agents):
- Desktop: 17 mock-DOM logical assertions passed, covering scoped searches/agenda, counts, date change, overlap, registration/duplicate guard, booking/status, demo exit/restart; final syntax check passed after aligning the inactive fixture.
- Mobile: mock-DOM functional smoke passed (agenda, date changes, searches/empty states, simulated lock/restore). Static unique IDs, label references, no URL-bearing resource/action attributes and 23 named methods <=10 body lines reported passed.
- Neither mock-DOM result is a real-browser result or a full SS-STD-001 architectural compliance result.

## Pending verification and limitations

Actual rendered desktop/mobile browser review, screenshot, real zoom/reflow, keyboard and screen-reader testing, installed PWA/offline proof and full 24-check review remain pending. A local headless screenshot attempt did not produce a verified screenshot. No new prototype CI run is claimed. No formal acceptance is granted. Brand colours are used; monograms are placeholders. Real authentication, clinic API, persistent records, offline synchronization, payments and clinical decision functions are not implemented. Desktop simulated mutations reset; mobile is a read-only demonstration with state previews. 

No merge, deployment, or live integration performed. All original acceptance gates stay mandatory. The checklist in PROTOTYPE-REVIEW.md remains the formal test plan, not completed acceptance evidence.
