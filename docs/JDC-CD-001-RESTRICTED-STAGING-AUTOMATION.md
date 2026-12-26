# JDC-CD-001 — Restricted staging release automation (review proposal)

Status: foundation only; no staging deployment, credential provisioning, production access, or clinical acceptance is authorized by this document.

## Purpose

Replace repeated workstation downloads and transfers with a controlled release handoff to the existing password-protected public preview. The current successful manual path remains available until the automated path has been independently reviewed and rehearsed.

## Release boundary

Only Janaki.Public.Web, Compose project janaki-public-preview, service public-web, and janaki-dev.sannasoft.com are in scope. No Caddy or DNS changes, no clinical API or PWA deployment, no database, no patient records, no request submission, no changes to Boekhouding, and no main/production promotion. Likeness consent is restricted to this preview.

## Phase 1 — artifact foundation

On each eligible develop push, CI builds and tests the public image and packages that same image (not an independent rebuild), with the exact source SHA, image ID, workflow run/attempt, and SHA-256 of the archive. Publishing a private artifact is not a deployment approval. The complete CI run, including the independent secrets job, must have succeeded. Review branches and pull requests may validate packaging but never publish the handoff artifact. No deploy credentials are needed in CI.

## Phase 2 — direct transfer design, not enabled

Prefer a host-controlled pull of a single specifically approved release artifact, rather than a general-purpose self-hosted GitHub Actions runner or remote shell on the shared VPS. The release reviewer approves the exact source commit, successful run, immutable artifact, expected previous image and permitted destination. The deployment identity must retrieve only Janaki release artifacts and must not possess repository write, broad server shell, Docker group membership, or production/Boekhouding privileges. Confirm GitHub account features and the supported method of enforcing environment approval before implementation; if independent approval cannot be enforced, keep manual release approval.

A separate, administrator-controlled fixed-scope release mechanism is required; the transfer credential is not the deployment authority. Credentials must be scoped, revocable and stored outside the repo; no private key, PAT, password, or login information belongs in source, artifacts or logs. Do not install a self-hosted runner with Docker access on the shared VPS. Avoid expanding inbound network access. No recurring or unattended deployment until a subsequent explicit activation decision.

## Required acceptance before activation

- Verify exact develop SHA, successful complete CI run, independent review and approved release artifact metadata, ZIP/archive integrity and loaded image identity.
- Check authenticated preview status, exact deployed asset content, disabled request intake, no indexing/caching, no host port, 512 MiB memory limit and isolation.
- Verify current Compose fingerprint, running image and rollback tag before replacing only public-web. Roll back on failed health, access, or continuity checks. Reject unexpected baseline, invalid artifact, concurrent release or wrong repository/branch.
- Verify protected Boekhouding baseline and post-update status; authenticated continuity separately with its own credentials.
- Rehearse on a disposable environment, including bad digest, wrong baseline, missing approval, failed startup, rollback, and cancellation. Record evidence without secrets.
- Verify access model and credential revocation with administrator; separately approve host-side setup and first restricted deployment. Preserve all clinical, operational readiness, accessibility and production gates.

## Remaining scope

Phase 1 can be reviewed and merged independently. Phase 2 is intentionally not implemented or activated in this PR. No user action is required to build the artifact; one-time administrator configuration will be required for direct server retrieval and a safe deployment authority. Until these gates pass, use the existing reviewed manual staging handoff.

## Phase 2A — Offline evidence verification (review candidate only)

`deploy/verify_release_bundle.py` is a read-only validator, not a deployment authority. Given a local artifact ZIP and three JSON records (administrator-approved exact release, trusted GitHub workflow run, trusted GitHub artifact metadata), it verifies repository, develop push, completed successful CI, run/attempt/commit/artifact binding, destination, archive byte count and SHA-256, exact archive members, image archive checksum and provenance. The approval record must be provided through a separate authenticated owner approval mechanism; a JSON file is not proof of approval by itself. GitHub metadata must be retrieved through an authenticated trusted read-only channel; caller-supplied fabricated data is not trusted. The validator does not check the actual loaded Docker image, actual previous running image, replay/consumption state, VPS permissions or authenticated health/continuity. These require the administrator-controlled fixed-scope release mechanism and explicit activation decision. Use an immutable private working directory and preserve the validated bytes throughout subsequent consumption; this offline validator does not guarantee concurrent file immutability. No credential entry, server-side install or deployment is introduced by this candidate.

Eleven synthetic tests cover valid and invalid evidence (failed run, branch, commit, expired artifact, destination, attempt, archive digest, image identity, unexpected members and inner archive digest). No production or staging credentials/data are used.
