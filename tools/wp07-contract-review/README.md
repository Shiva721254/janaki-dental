# WP07 independent contract review

This diagnostic reproduces adapter findings for contributor commit `c34587b42b8c4e024769803273cac950f6620693` against exact server contract baseline `af0c3f1e3b9e4f29a81ae57a13697b32437a8946`. It is not a final live-HTTP/browser acceptance suite. The script uses Git objects to copy real contract source, the real strict parser, the exact AuthMeResponse record and client adapter sources into a fresh temporary .NET project. No credentials or real patient data are used. It returns nonzero on any failed probe; intentionally not registered in the main solution/CI because the UI is not integrated and the defects remain open. Adapt probe wiring when the actual integrated APIs and verified receipt context change.

From the repository root, with both exact commits present locally and .NET 10 SDK:

```powershell
pwsh -NoProfile -File tools/wp07-contract-review/Run-ContractReview.ps1 -RepositoryRoot . -ServerCommit af0c3f1e3b9e4f29a81ae57a13697b32437a8946 -ClientCommit c34587b42b8c4e024769803273cac950f6620693
```

Expected finding on these immutable SHAs: 2/7 passed, 5/7 failed. Positive controls verify that the legacy mocked invalid payload really is rejected by the server parser, and the valid update preserves `9007199254740993` exactly. Failed probes: missing real MFA field, numeric roles not deserializable, patient permission mismatch, HTTP 200 signed conflict marked successful without verified context, and invalid receipt marked successful. The fixture is synthetic. The receipt probe does not establish a correctly hydrated keyset/outbox or prove a complete conflict journey; require the full live E02/E03 browser flow before acceptance.
