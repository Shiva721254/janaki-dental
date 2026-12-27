# JDC-P03 WP01–WP05 integration candidate evidence

27 December 2026. Owner authorized isolated integration and synthetic CI only. No merge or deployment.

- Draft PR #42: https://github.com/Shiva721254/janaki-dental/pull/42
- Exact candidate: `397fbe9652f50b54527652179b2a2e16742913dd`, sole parent `b33827ac76cd966f55fcf8851356e63b7e48acd3`.
- Accepted source: `64ce38c01c61b9ccb8ef80929a8267e0c6393610`; common base `46f559dcc6d3f6fbdf040cf426e10a3935ff70ef`.
- Independent exact-head source/scope review PASS: 95 changed paths; 92 exact accepted-source blobs, three reconciled paths, no unexpected paths/removals. Program.cs preserves current framework asset content-type startup fix while incorporating accepted composition. CI is current develop YAML with only the four-module coverage step name changed; four current jobs, pinned actions, release restrictions and checks remain. PROJECT_STATE.md retains existing state plus bounded candidate record. This review is not clinical/security/operation acceptance or test execution.
- Exact-head synthetic CI: https://github.com/Shiva721254/janaki-dental/actions/runs/52108894472. At initial observation, secrets-scan, isolated-root-fixtures and isolated-rollback-fixtures completed successfully; build-test-and-gates in progress at tests with coverage. Recheck final result before any acceptance decision.
- Independent staging preparation: artifact 17948734793 remains unexpired and verified local ZIP matches. Local Docker access still denied. Candidate-specific rehearsal NOT RUN and fresh authorized live baseline/rollback identity pending. No server changes or deployment.
- P03 formal 5/8; P00–P02 accepted; WP06–WP08, E06 specialist decision, WP06-AT-04, full WP06-AT-12, V16/V18 and all outstanding original gates remain open. P04 and P05 held; P06 conditional; WP08/R9 held. Synthetic only, no real data, actual clinic bridge, live bookings, payment activation, production or unrelated service changes. No merge or deployment without applicable owner approval. All work within ChatGPT/Codex.
