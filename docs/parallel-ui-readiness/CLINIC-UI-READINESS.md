# Janaki Clinic — Staff UI readiness packet
**Status:** design proposal only | **Base:** GitHub develop e9f6483fefd9e0b4e95b987b4e522005c0352e54 (27 December 2026)

## 1. Verified baseline and boundary
The P03 WP01–WP05 integration in PRs 42/43 provides staff access, patient registry, treatment catalogue and appointments service/API contracts and integrated synthetic regression. Project state records 416 tests and limited mobile shell browser evidence (5/5); that is not acceptance of these screens. At the pinned revision the Clinic.Client remains a branded Blazor WASM PWA shell; Clinic.UI has a shell banner, not receptionist workflows. This proposal is not implemented or independently accepted.

Preserve P00–P02 accepted; P03 conditionally recognized, 5/8 work packages; P04/P05 held; standalone synthetic P06 WP01–WP07 conditionally accepted. E06, WP06–WP08, WP06-AT-04, full WP06-AT-12, WP08/R9, V16, V18 and all other gates stay open as applicable. No source or remote changes, real patient data, live appointments, real payments, public-clinic bridge, persistence of patient data in client storage, offline writes, deployment or new gate approval. All demonstrations use isolated synthetic records.

## 2. Information architecture (proposed, not existing routes)
Staff-only clinic origin, separate from the public site. Use the existing Janaki identity, a light neutral workspace, clear accessible headings, restrained teal/sage accents, concise labels, and a consistent error/status treatment.

    Desktop / tablet
    +---------------------------------------------------------+
    | Clinic | Today's clinic date (NPT) | Role | Sign out    |
    +---------------+-----------------------------------------+
    | Overview      | Today                          [Date]   |
    | Patients      | Scheduled | Completed | Cancelled       |
    | Catalogue     | (counts from authorized day result only)|
    | Appointments  | Today's appointments [View day]        |
    |               | Time   | Chair | Status | Open          |
    |               | [Find patient]   [New registration]*    |
    +---------------+-----------------------------------------+
    *Only when authorized and synthetic environment permits.

Mobile: compact header + navigation menu, one-column content, accessible date controls, appointment cards ordered by time; never hide critical actions on hover. Avoid calendar drag-and-drop as sole input. Provide row/list alternative to visual calendar. Dashboard does not display charts, billing, clinical notes or cross-role patient aggregates. Proposed internal navigation: Overview / Patients / Treatments / Appointments; paths and screen titles to be agreed during UI approval, not claimed as live.

## 3. Screen and behavior design

### A. Receptionist overview
- Authenticate and establish server session first. Refresh current staff permission information; never derive authority from cached role or route alone.
- Show local clinic date, authorized daily appointments counts by returned status, and a compact daily list. If authorized data has not loaded, show loading/error, never a misleading zero. Do not fetch an entire patient registry just to populate overview.
- Actions: search patients, register synthetic patient, select clinic day, open appointment detail; show only applicable authorized capabilities. Sign-out/disconnect clears in-memory patient views, prevents further protected navigation and returns to a safe shell.
- Example: synthetic three appointments on 27 Dec may show two scheduled and one completed; derive totals directly from authorized results. Do not infer clinic-wide totals for a limited role.

### B. Patient search and registration
- Search explicit submit using normalized name or exact phone per verified server behavior; no unrestricted default listing, no per-keystroke requests, no search terms in frontend navigation URLs, feedback for empty/no results/limit. Backend search request already uses a query parameter: plan log redaction/no recording of query/demographic data; do not assume that is proven.
- Result rows: clinic number, full name, active status; minimize other demographics by default. Open details only via approved scoped read. Maximum backend result limit 50; do not fabricate pagination or global count.
- Register/edit: clinic number, full name, phone, optional birth date, non-clinical notes only, as permitted by the exact DTO. Allocate stable ID once for registration; preserve returned record version for edits. Never collect diagnoses or clinical notes in this screen.
- Duplicate warning: show available authorized matching records via allowed reads, with explicit confirmation, cancel or return to an existing record; never automatically set ConfirmDuplicate. Update/deactivation requires expected row version; show stale-data reload/review, not last-write-wins. Deactivation is not deletion. Inactive patient cannot be selected for new booking.
- Restricted users: assigned-patient search/read only when server allows; no registration/edit/deactivate for that scope. If a record is denied, display generic access state, without revealing existence or identifiers.

### C. Treatment catalogue
- Active treatment list with code/name, duration and NPR fee per exact contract; filter locally only on currently authorized data. Clearly mark inactive when viewing an authorized management listing.
- Receptionist, dentist and assistant read views have no write affordances. Administrator and Owner may receive write controls under the verified provisional permission model; revalidate via server.
- Admin/Owner proposed create/update/deactivate/reactivate forms use exact DTO, decimal fee, version, validation and confirmation. A treatment is a catalogue entry, not an invoice, charge or payment. Do not deduce monetary totals or enable billing.
- Appointment selection lists only active eligible treatments. Historical entries may display safe unavailable/inactive state rather than changing past appointment data.

### D. Appointment day calendar
- Day list/calendar synchronized using a selected Asia/Kathmandu date. Display clinic-local time (UTC+05:45); serialize UTC start/end at API boundary. Date stepping and today action must use clinic date, not device date.
- Columns/rows: time, chair, status, assigned dentist where an authorized display name can be resolved. Current DTO carries patient/dentist IDs, not display names. For patient display, only record-scope reads and minimum information; dentist selector/display-name source requires an approved existing contract or explicit new decision. No bulk patient lookup, fabricated staff list, joins/database reads across modules, or implicit permission widening.
- In synthetic mode only: select active patient, eligible dentist, optional treatment, chair > 0, start/end; submit once with stable ID. Server validates references, eligibility and collisions.
- Edit: reschedule or change status with expected version; show explicit review of proposed slot and conflict/validation outcome. Use only supported values: scheduled, completed, cancelled, no_show; do not invent transitions or hard delete. Server has final transition authority.
- On 409 overlap, prompt to choose another time/chair; on stale version, refetch authorized state and confirm before resubmitting. Never auto-retry a mutation after uncertainty. A timeout is not proof of failure; reconcile authoritative state first.
- Dentists without write permissions see only their own appointments (per verified AppointmentPolicy), not whole-clinic counts. Other roles use only server-returned scoped rows.

## 4. Contract mapping at pinned revision
| Area | Verified API surface | UI boundary |
| --- | --- | --- |
| Staff access | GET /api/v1/auth/me; GET /api/v1/auth/csrf; POST login/logout | Existing session and antiforgery contract; no credential storage. |
| Patient registry | GET /api/v1/patients?search=...; GET /api/v1/patients/{id}; POST collection; PUT /{id}; POST /{id}/deactivate | Explicit search, 50-result max, stable patient ID, expected row version, duplicate-warning confirmation. |
| Catalogue | GET /api/v1/catalogue/treatments[?includeInactive=...]; GET /{id}; POST collection; PUT /{id}; deactivate/reactivate operations | Active by default; read vs manage; versioned updates; non-billing. |
| Appointments | GET /api/v1/appointments?clinicDate=YYYY-MM-DD; GET /{id}; POST collection; PUT /{id}; POST /{id}/status | Authorized day result, stable ID, versioned updates, UTC boundary, authoritative overlaps. |

Server responses determine state: 400 validation, 401 authentication/session transition as applicable, 403 forbidden, 404 unavailable and 409 domain conflict (map approved error codes to concise user messages); 200/201 only represent success when contract confirms it. Use antiforgery where required and no-store API responses. No client security claims without actual testing.

| Role (provisional; V16 pending) | Patients | Appointments | Treatments |
| --- | --- | --- | --- |
| Receptionist | Manage only if server registry policy grants | Read/write | Read |
| Dentist | Assigned read only when server permits | Scoped read; own appointments when no writer permission | Read |
| Dental assistant | Assigned read only when server permits | Read | Read |
| Administrator | Manage only if server registry policy grants | Read/write | Read/write |
| Owner | Only granted registry scope; no assumed override | Read | Read/write |
| Anonymous/inactive/unknown | Denied | Denied | Denied |

Patient registry service has separate Manage/AssignedRead/Denied policies; do not infer eligibility merely from the table. Role matrix is a design sketch, not a finalized grant list. UI affordance hiding is never an authorization boundary.

## 5. Synthetic review checklist (future evidence, none executed)
| Scenario | Expected design behavior |
| --- | --- |
| AUTH-01 signed-out/inactive/session expired | Protected UI unavailable; clear in-memory records; no sensitive content. |
| AUTH-02 scoped dentist and direct record navigation | Only own authorized appointment rows and authorized patient read; generic deny; no cross-role totals. |
| REG-01 name/exact phone search and empty results | Minimal authorized results; clear no-results and limit state; no default registry dump. |
| REG-02 register, duplicate warning | No implicit duplicate override; explicit review/confirmation and stable request ID. |
| REG-03 conflicting edit/deactivation | Required row version; authoritative reload and confirmation; no silent overwrite. |
| CAT-01 reader vs manager | Only backend-authorized mutations; NPR display and duration; inactive treatment excluded from new appointment. |
| CAL-01 Nepal date boundary | Device in other timezone still sees clinic day; UTC serialization is consistent. |
| CAL-02 overlapping booking, invalid reference, stale update | Display correct server outcome, retain only permitted temporary form state, require deliberate correction. |
| CAL-03 status update | Supported states only; no unauthorized action or fabricated transition. |
| UX-01 keyboard, 200% zoom, 400%/320 CSS px reflow | Logical tab order, visible focus, labels, accessible error announcements, no horizontal overflow except genuinely essential content with accessible alternative. |
| UX-02 touch and screen reader | Adequate targets, non-color status cues, proper headings/table association, meaningful controls. |
| PRIV-01 online-only disconnect/logout | No patient payload stored in persistent browser cache, IndexedDB, localStorage or service worker; avoid telemetry/console/search logs; verify browser traces with synthetic data. |
| DEF-01 held work | No exposed clinical charts, invoices, payment, real-world booking, offline queue or production endpoint changes. |

These identifiers are design checklist references only, not replacements for formal acceptance identifiers. Evidence required before UI acceptance: isolated synthetic fixture, screenshots at desktop/mobile/zoom, keyboard and screen-reader observations, contract and CI regression output, independent review, reproducible exact revision and explicit approval. Preserve all original formal acceptance requirements, including specialist review.

## 6. Implementation sequencing recommendation (approval required)
1. Agree screen boundaries, role and display-name decisions (0.5–1 engineering day).
2. In an isolated branch, build shared authenticated shell and controller/service adapter interfaces, view models, route/loading/denied states; dependency baseline (1–2 days).
3. Parallel UI slices after shared interface freeze: patient search/registration (2–3 days), catalogue (1–2 days), appointment/calendar (2–4 days), with shared shell/mobile responsive verification (1–2 days). Calendar write form must wait for approved eligible dentist selector contract. Estimated 4–7 working days elapsed for small isolated slices, excluding formal reviews and external gates; not a promise.
4. Integration/review/CI and design checks (1–2 days), with one integration owner and no merge until all applicable approvals. Do not treat this proposal as authorizing production or restricted deployment.
5. Keep WP07 offline/sync, clinical workflows and P04/P05 held features as explicit later tracks; no synthetic UI shortcut across module boundaries.

Engineering rules: SS-STD-001 v1.0, MVC separation, SOLID/DRY, service and repository interfaces, maximum 10 physical lines per method, Blazor presentation separate from service/domain logic, module interactions only via contracts, deny by default, typed errors and clear test seams. Use existing source and architecture rather than extending public website to host staff data. No new packages or API contracts implied by this packet.

## 7. Decisions still needed
- Confirm provisional role/persona affordances against V16 and actual patient-registry policy before finalizing UI permission matrix.
- Approve minimum-information dentist selector/display-name source and record-scoped patient labels for day view; verify supported contracts.
- Agree the actual authorized clinic UI route/origin, synthetic fixture and test harness; validate current authentication/antiforgery behavior and data minimization/logging with evidence.
- Approve UI visual layouts and online-only scope before implementation, then formal review of isolated changes.

**Sources reconciled at exact GitHub develop:** AGENTS.md; project state, architecture and P03 implementation plan; pinned SS-STD-001 master and C#/TypeScript rules; Clinic.Client and Clinic.UI tree; patient, treatment, appointment and auth controllers/contracts and services; AppointmentPolicy. No runtime tests were run for this design packet, no GitHub files changed, and no deployment was attempted.
