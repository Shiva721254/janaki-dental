# JDC-BRAND-001 — staff PWA startup remediation

Clean browser run `51969305560` and exact pre-brand baseline diagnostic `51969719389` reproduced a staff PWA startup failure: the generated ICU runtime asset was not recognized by the default static-file media-type provider, so normal fallback authorization returned HTTP 401 and the browser correctly rejected its integrity validation. The issue predates branding.

The correction recognizes only direct fingerprinted ICU assets from the three published .NET 10 families under the framework directory and delegates all other paths to the unchanged default content type provider. Standard static-file resolution still requires the actual published file. No authorization policy, integrity validation, globalization, API behavior, unknown-type serving, clinical functionality or deployment configuration is changed. Direct provider tests, actual published-container browser startup, file type and byte verification, existing negative API checks and exact-head CI/review remain required. If a later SDK changes the fingerprint format, review and test the new manifest rather than broadening the policy.

No clinic or production deployment, acceptance, real data or outstanding gate closure is implied.
