# JDC-PWA-UI-READINESS-001 — mobile staff experience

**Date:** 27 December 2026. **Status:** design/readiness only; no application implementation, deployment, formal acceptance or changes to the repository.

## 1. Verified reference and scope

- Develop after PR #43: `e9f6483fefd9e0b4e95b987b4e522005c0352e54`; post-merge CI `52111781676` passed. P03 WP01–WP05 server/module functionality is integrated and formally accepted; P03 remains 5/8.
- Hosted proof workflow `52111730440` on review commit `9f00738ec705d6c5ba3d4b5ec58e03b73e47c610` passed the bounded synthetic staff-shell checks. Source and deploy trees match current application: `b8347e56a7b24eba2da895a3d300deda2aaea88f` and `67be261be1f6cb530f6414bf6ffd4271bdaa7b5c`. Five viewport widths 320/360/375/768/1280 CSS px, hydration, local branding/manifest and three ICU byte/type checks were executed. Artifact `17977360771` is separate evidence. Page-level request interception was bounded, not whole-browser isolation proof. No screenshots were manually inspected in this task.
- Current develop contains the approved branded shell, not a fully functioning staff workspace. The earlier conditional full P03 candidate `a9b4d4eb39fa95f3c83b2c27d2ef64377011417f` contains ClinicWorkspaceShell, PatientManagementPanel, AppointmentSchedulePanel, TreatmentCataloguePanel, LockAndReauthPanel, OfflineStatusBar and PendingSyncConflictPanel. Use these as design references only; no broad merge, code copy or gate inference.
- ADR-03: one responsive Blazor WASM PWA for web/mobile; native iOS/Android are explicitly future decisions. Existing versioned clinic APIs, module interfaces and server authorization remain authoritative. Public website and clinic remain independently hosted/data-separated.
- This work proposes layouts and state semantics for already-accepted backend scope. WP06/WP07/WP08 implementation, clinical/billing operations, offline recovery, real patient data and new endpoints/routes are not authorized. Use fictional placeholders only; avoid real patient records, account identifiers or credentials in design/evidence.

## 2. Mobile information architecture proposal

Keep the approved small logo, clinic name, ivory background and sage/teal accents. Use the existing local assets; no third-party fonts, trackers or remote icons. Keep the approved #15574E UI action and #253E38 ink; decorative #638B7C eucalyptus/#D39A84 peach/#E2EBDF sage are not substitutes for readable text, borders, active/focus states. Target WCAG 2.2 AA but do not claim compliance before verification.

At narrow CSS widths, use a compact header and in-flow primary section control, not a fixed bottom bar that covers forms/keyboard focus. At wider viewports, the same section controls may align horizontally. Preserve one stable main landmark, visible skip link, clear active-state text and semantic keyboard behavior. Avoid inventing separate route structure; these are mock section labels only.

| Proposed section | Mobile emphasis | Existing source/constraint |
|---|---|---|
| Schedule (default proposed after authorized session) | Today's appointments, narrow daily agenda; optional weekly date switch | AppointmentSchedulePanel historical candidate; exact role permissions and server time authoritative |
| Patients | Explicit search, compact result cards, selected demographic detail | PatientManagementPanel historical candidate; only permitted records |
| Catalogue | Active treatment list with duration and explicitly labeled NPR fee | TreatmentCataloguePanel historical candidate; modify only when authorized |
| Session status | Account/session indicator and lock affordance; future sync-status visual state only | Existing auth/access architecture; offline lock/status functionality remains held |

Only show navigation when session and server permissions allow. The proposed default schedule and labels need owner design review; do not infer that every role can see all sections or records. V16 remains open. For an unauthorized/locked user, show only the applicable authentication/lock state and safe generic instruction; never render previous user's identifying information.

## 3. Narrow screen layout examples (fictional wireframes)

### 3.1 Schedule agenda

```text
[Janaki Dental Clinic]               [Session]
[Schedule] [Patients] [Catalogue]  <-- permitted only
Schedule • Asia/Kathmandu (clinic time)
[Previous day] [Today: date] [Next day]
[Daily] [Weekly summary]
08:30–09:00 | Chair 1 | Booked
  Patient: Example A   Treatment: Example 1
  [View details] [Actions if authorized]
09:00–09:30 | Chair 2 | Cancelled
  Patient: Example B   Treatment: Example 2
[Book appointment — permitted online user only]
```

- Show time, date, chair and status before secondary fields. Keep one card per appointment; no horizontal page scroll at narrow widths. Weekly summary is a selectable sequence of dates/agenda rows, not a dense calendar forced into 320px.
- Preserve clinic-local Asia/Kathmandu labels; server UTC storage and clinic time boundary remain authoritative. No automatic appointment confirmation, inferred availability or local collision decisions.
- Proposed booking/reschedule UI should use permitted patient/catalogue selections rather than requiring users to type UUIDs (historical review candidate currently shows UUID inputs). Dentist/chair choices require approved data contract and permission review; do not invent new API. If existing authorized selection data is not available, block feature implementation and request contract review. Keep server state/version authoritative, cancellation confirmation explicit, and reschedule action reversible before submission.
- On a conflict or stale version, display a generic message, refresh authorized schedule, and require explicit reconfirmation; no automatic overwrite or fake success. Do not retain or show another patient's conflict details unless the server legitimately returns authorized information.
- State pending only while request active; duplicate taps disabled. On lost response, never assert saved: show outcome unknown, request safe reconciliation per accepted backend contract. Do not simulate offline booking as implemented.

### 3.2 Mobile patient directory

```text
Patients
[Search by approved name/clinic number/phone] [Search]
[Clear search]   [Register patient if permitted]
Example A  ·  DEMO-001
  Demographics only • Active
  [View] [Edit if authorized]
Example B  ·  DEMO-002
  Demographics only • Inactive
  [View if authorized]
```

- Use explicit search submission and loading state, a result count only after server response, clear button with accessible name, empty state distinct from denied/network failure. No medical history, chart, notes with diagnoses, attachments or billing.
- Display minimum authorized details; avoid full phone on list by default (design proposal), clinical number and name only if permitted; show phone/DOB only in an authorized details context subject to V16. On logout/lock/role changes wipe any prior view and sensitive form contents.
- Patient registration: visible labels for approved demographic fields, server-side validation and duplicate warning; preserve an explicit intentional-duplicate confirmation only when authorized and required. Do not treat free-text non-clinical notes as clinical record. No offline registration.
- Patient details/edit: version-based update, audit trail server-side, deactivate confirmation and denied/error states. Cancel/back returns focus to prior control without redisplaying data after a lock or account switch.

### 3.3 Compact catalogue

One treatment row/card: approved name/code, duration (minutes), fee (NPR exact decimal), active status. An empty list, denied view or network error has clear text. Existing treatment deactivation hides it from new bookings while historical references remain; no invoice, collection or payment controls. Catalogue write controls only for permitted roles.

## 4. Shared interaction and status requirements

| State | Display / expected behavior | Scope |
|---|---|---|
| Startup / checking session | Branded shell, meaningful text, no patient content until authorization | Current shell design baseline; real browser proof already bounded PASS |
| Online / loading | Clear indication of current task, do not announce repeated transient changes | Design proposal, WP07 implementation gated |
| Empty result | "No matching records" only for successful authorized empty response | Design proposal |
| Validation or conflict | Field-linked guidance, error summary, status other than color; safe return path | Proposed use of accepted P03 server semantics |
| Session expired / denied | Safe generic instruction; clear previous view; no privilege inference | Existing deny-by-default rule; actual UI integration gated |
| Network unavailable | Explicit unavailable state, no claim of successful write or data freshness | Design only; no new cache |
| Future offline pending / conflict / sealed | Distinct visible text and status; don't disclose sealed details or discard unsynced operations | Placeholder design reference only; implementation requires WP06/WP07 authority |
| Future local unlock expiry | No new offline writes, no decrypted views, clear online reauthentication requirement | Gated; current proof explicitly bypassed service worker |

Target touch controls ~44x44 CSS px when feasible, consistent spacing; preserve visible focus, meaningful button labels and strong contrast. Announce appropriate loading/status updates politely, errors once; don't announce patient data or secrets in diagnostics. Support password manager/autofill only through approved auth architecture. No unapproved auth/session, recovery, storage, cache or API changes.

## 5. Manual verification matrix (NOT RUN unless noted)

Run only against exact approved synthetic application build in a disposable, isolated environment. Record candidate SHA, source/deploy trees, image/publish identity, browser/device/OS versions, viewport, input method, reviewer/date, expected/actual and evidence. No production or real data. Actual manual verification must not be replaced by a simulated viewport or syntax check.

| ID | Test | Expected evidence | Current status |
|---|---|---|---|
| M01 | Hydrated branded shell at 320/360/375/768/1280 CSS px in fresh browser profiles | One heading, approved logo, no page overflow, correct manifest | Hosted bounded proof PASS; new proposed views NOT RUN |
| M02 | Actual browser 200% zoom and narrow reflow; inspect browser/site controls | Content and controls usable, no unintended horizontal scrolling, focus not obscured | NOT RUN |
| M03 | Keyboard-only entry, section switch, search, form submission, confirmation/cancel and focus restore | Logical tab order, skip link, clear focus, no trap, meaningful labels | NOT RUN; WP07 integrated scenario held |
| M04 | Forced colors/high contrast, text zoom, light/dark system settings | Readable boundaries, text and actionable focus; color never sole signal | NOT RUN |
| M05 | Screen reader on supported desktop/mobile browser | Landmark/heading order, label names, polite status and error announcement; no unauthorized sensitive detail | NOT RUN; auditory verification mandatory |
| M06 | Portrait/landscape actual supported device, soft keyboard and touch targets | No clipped form fields or overlay controls; safe scrolling and focus | NOT RUN |
| M07 | Installed supported PWA browser/device icon, maskable safe area and launch | Correct manifest/local icons, installed-device visual/launch evidence; not browser shell substitute | NOT RUN |
| M08 | Role-restricted synthetic flows, denied/expired session, lock and account switch | No old or unauthorized view; clear safe feedback; server negative checks | NOT RUN for proposed UI; WP07/field gates remain |
| M09 | Appointment conflicts, stale version, retry/outcome unknown; compare exact server records/audit | No duplicate booking, no silent overwrite, correct user feedback | NOT RUN for UI; existing backend CI separate |
| M10 | Actual installed workstation storage persistence/cold reboot and real V18 link | OFF-02/OFF-05/V18 exact field evidence; sealed outbox and appropriate warnings | NOT RUN; specialist/field evidence mandatory |

## 6. Implementation sequencing recommendation

- Wave A: owner/design review of narrow layouts, section labels, field hierarchy and patient-detail minimization. Reuse shared design patterns from parallel clinic track; reconcile any disagreement before source changes.
- Wave B: after explicit WP07 integration/implementation authorization, reconcile the existing conditional candidate rather than duplicate its UI services/components. Keep current approved branded shell and startup correction. First review source boundaries and role contract; add exact synthetic regression tests against authorized scope. Do not implement E06/WP06, WP08, clinical or billing features without their own authorization.
- Wave C: execute exact integrated browser/manual evidence and independent review, including candidate-specific CI all four jobs, existing guards, 10-line methods and coverage policies. Field obligations cannot be waived by tests. No merge/deployment without applicable owner approval.
- First design-review packet estimated 0.5–1 engineering day including coordination; runtime/manual effort depends on actual authorized devices and environment. No completion/date promise.

## 7. Preserved gates and references

P00–P02 accepted; P03 5/8. WP06–WP08, E06 specialist decision, WP06-AT-04, full WP06-AT-12, V16/V18, OFF-02/OFF-05, OP-02, P04/P05 decision gates, P06 conditional standalone scope, WP08/R9, manual accessibility, release and all original requirements remain unchanged. No native apps or real clinical/payments data, no deploy or production release.

Reviewed sources: AGENTS.md; docs/ARCHITECTURE.md; docs/P03-IMPLEMENTATION-PLAN.md; docs/JDC-BRAND-001-INTEGRATION.md; docs/JDC-BRAND-001-PWA-STARTUP-REMEDIATION.md; pinned docs/engineering/standards/SS-STD-001-master.md and C#/TypeScript language guidance; develop PROJECT_STATE.md (historical pending checkpoint reconciled by latest CI in coordination track); exact historical conditional UI components and P03-WP08-INTEGRATED-ACCEPTANCE.md; hosted proof run 52111730440.
