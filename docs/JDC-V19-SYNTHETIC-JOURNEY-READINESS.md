# JDC-V19 - bounded synthetic patient journey readiness

Parent: independently verified V18 candidate 46f79309091b415a64e5f174f4cdc2c9d4d33758. Isolated candidate only.

## Scope
- Clinic and appointments: preserve advisory draft context during same-snapshot registry selection changes; invalidate on new snapshot, date or ineligible scope. No appointment or status is changed.
- Mobile: preserve the selected visible slot on same-snapshot parent rerender; clear on filter/snapshot changes. Move keyboard focus to an enabled equivalent navigation control or selected detail at a boundary.
- Administration: local chair filter for the scheduled worklist; day-wide totals stay unchanged. No operational queue or patient identity exposure.
- Public: standalone fictional request review editing and clearing; no real contact, booking or clinic bridge. Existing default-disabled submission, validation and antiforgery retained.
- QA: preserve inherited browser assertions and exact fixture GET count, add new continuity/focus/filter checks and focused tests. No gate closure implied by source changes.

No live integrations, patient data, actual clinic bridge, merges or deployments. Synthetic Debug mode remains rejected in Release and cannot be combined with alternate synthetic UI mode.

All outstanding architecture, acceptance, operational, security and manual gates remain open, including P03 conditional 5/8; WP06-WP08, WP06-AT-04/full WP06-AT-12, E06 specialist decision, P04 D01-D06/D08, P05 B01-B10, P06 WP08/R9, architecture V16/V18 (not iteration labels), OFF-02/05, OP-02, WEB-01 and real media/TLS/manual auditory accessibility, production key handling/restore and breached-password review. No formal acceptance, full WCAG/real-device verification or release authority.
