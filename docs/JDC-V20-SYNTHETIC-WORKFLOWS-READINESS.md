# JDC-V20 - bounded synthetic connected workflow readiness

Parent: independently verified V19 candidate a412d079d50781a943325d19578bc18d405a8baf. Isolated candidate only.

## Scope
- Clinic/appointments: explicit handoff of the eligible, loaded scheduled 30-minute appointment for exactly one retrieved active patient with a nonempty identity from desktop to both existing advisory review forms. Default is unlinked; opt-in clears stale outcomes, and unlink, hidden row, refresh or date changes invalidate the handoff. No status, schedule, permission or availability is confirmed or changed.
- Mobile: optional retrieved-patient-only filter intersects existing chair and status filters; default shows loaded rows with restricted names, clears selection on filter changes, resets on new date/snapshot, preserves existing keyboard navigation.
- Administration: optional Kathmandu start-time band (morning/afternoon) combines with chair filter, with day-wide totals unchanged. All includes overlap rows from a prior day; time bands use starts on selected date only. Reset and snapshot/date changes clear filters.
- Public: form and last-reviewed summary navigation in the standalone fictional request review. Preserve valid input validation, antiforgery, default-disabled actual submission and isolated receipt tests.
- QA: preserve all prior browser checks and fixture request count; independent review and fresh hosted tests. No gate closure implied by source changes.

No live integrations, patient data, actual clinic bridge, merges or deployments. Synthetic Debug mode remains rejected in Release and cannot be combined with alternate synthetic UI mode.

All outstanding architecture, acceptance, operational, security and manual gates remain open, including P03 conditional 5/8; WP06-WP08, WP06-AT-04/full WP06-AT-12, E06 specialist decision, P04 D01-D06/D08, P05 B01-B10, P06 WP08/R9, architecture V16/V18 (not iteration labels), OFF-02/05, OP-02, WEB-01 and real media/TLS/manual auditory accessibility, production key handling/restore and breached-password review. No formal acceptance, full WCAG/real-device verification or release authority.
