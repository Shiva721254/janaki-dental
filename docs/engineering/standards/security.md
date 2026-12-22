# Security and privacy
- Threat-model sensitive features and trust boundaries. Deny by default, enforce authorization server-side and verify resource ownership.
- Validate untrusted input at boundaries; encode output by context; use parameterized SQL. Apply CSRF protections for cookie-authenticated state changes, secure cookies, appropriate CORS, and rate limits.
- Store secrets outside source control, use least-privilege credentials and rotate exposed keys. Never log passwords, tokens or unnecessary personal data.
- Prefer maintained authentication mechanisms and supported cryptographic libraries; protect data in transit and at rest according to risk.
- Scan code, dependencies and secrets; triage findings with evidence. Critical unresolved defects block release.
- Minimize collection, access and retention; use synthetic development data. Establish incident response, backup/restore and audit logging appropriate to risk.
- Legal obligations vary by project; verify applicable privacy and sector rules with qualified review before handling real healthcare/financial data.
