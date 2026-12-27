# JDC-V18 — bounded synthetic lifecycle readiness

Parent: verified V17 candidate 5a52876986811ea4a78aa03f4826686821b3cc05. This is an isolated development candidate, not an accepted or deployed release.

## Authorized scope

- Clinic: explicitly select a retrieved patient to narrow the desktop appointment view; selection and snapshot changes reset the filter. Registry selection changes also conservatively clear other transient local reviews on workspace rerender; users must rerun the review.
- Appointment: review hypothetical terminal status transitions from scheduled, using only the currently loaded synthetic snapshot. Completed/no-show before the scheduled start is rejected; cancellation is advisory. No server permissions, current version, clinical decision, availability, or write is established.
- Mobile: step through visible agenda rows without changing the snapshot or exposing nonretrieved patient names. Native controls are keyboard-operable; focus retention across moving cards is not established.
- Administration: daily ordered scheduled slot list with time, chair and status only; not a live operational queue.
- Public: optional fictional request review using existing validation and antiforgery; no persistence or booking from review; existing default-disabled submission and isolated fixture receipt behavior retained.
- QA: focused independent tests and isolated Chromium proof; preserve all inherited checks and exact fixture GET boundary. Results recorded only after execution.

No live integrations, patient data, actual clinic bridge, merges or deployments. Synthetic Debug mode is rejected in Release and cannot be combined with the alternate synthetic UI mode.

All outstanding architecture, acceptance, operational, security and manual gates remain open, including P03 conditional 5/8; WP06–WP08, WP06-AT-04/full WP06-AT-12, E06 specialist decision, P04 D01–D06/D08, P05 B01–B10, P06 WP08/R9, architecture V16/V18 (not iteration labels), OFF-02/05, OP-02, WEB-01 and real media/TLS/manual auditory accessibility, production key handling/restore and breached-password review. This candidate does not grant formal acceptance or release authority.
