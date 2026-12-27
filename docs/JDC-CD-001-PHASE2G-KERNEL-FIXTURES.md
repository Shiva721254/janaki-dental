# JDC-CD-001 - Phase 2G protected handoff integration and kernel fixtures

Status: test-only draft from the merged Phase 2F read-only inspection. Neither the inspection nor these tests authorize a deployment. No credentials, real release files, network, Docker, external commands, VPS changes or privilege escalation.

The added integration tests exercise the complete internal record + archive check with pinned synthetic bytes and mocked directory/open boundary, holding streams until validation ends. They cover normal inspection, early pin rejection and archive digest rejection with stream disposal.

The added POSIX tests use only disposable temporary directory fixtures. They exercise missing file, FIFO, hardlink, wrong mode, metadata change and nonroot denial; if executed as an unprivileged user, some rejection cases may fail on owner policy before isolating the target reason. Two tests deliberately mock file policy to exercise actual descriptor read, metadata change detection and descriptor close. Neither establishes ownership acceptance. Genuine root-owned success and mismatch cases are conditionally enabled only in an already-root disposable test environment; no elevation is requested, and these must never use live VPS release data. Fixture permission restoration enables temporary-directory cleanup.

Windows local run: 36 discovered, 25 passed, 11 POSIX-only skipped, including inherited tests; 3 new integration tests passed. Exact-head independent review, ordinary Linux CI, genuine root-owned disposable test validation, evidence authenticity and freshness, operational storage/lease/crash recovery, actual isolated deployment/rollback and restricted staging checks remain separate. No real deployment controller activation, release replacement or gate closure.
