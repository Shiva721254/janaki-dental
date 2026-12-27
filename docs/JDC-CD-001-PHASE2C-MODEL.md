# JDC-CD-001 - Phase 2C synthetic transaction model

Status: review candidate only. No live release mechanism is implemented or enabled.

## Evidence baseline

Develop `337b57ff019a3b6ad76fcdf6b219c78107be22ce`, post-merge CI `52025431620` passed. PR #31 evidence comment `8106987504` records the successful one-shot retrieval, protected handoff, archive verification, and owner-reported local previous/candidate/previous image smoke test. This is not a successful live deployment or an automatic rollback test.

## Scope

The model has no filesystem persistence, host addresses, credentials, Docker commands, network, or external adapters. Its fictional flags and identifiers are not proof of actual approval or evidence. The model tests policy transitions only; `rehearse` is its only supported transaction entrypoint, not a host security boundary. The exclusive lease and consumed set are process-local; they are not a durable or cross-process gate. The lock-conflict test is not a parallel race. Apply, startup, verification and post-mutation cancellation faults share one modeled branch; they are not injected real infrastructure failures.

The model expects preflight rejection without effects, cancellation before mutation without consumption, exclusive lease through the transaction, consumption before simulated mutation, exactly one simulated restoration on failure, and a sticky manual-intervention hold on failed or unverified restoration. Tests exercise successful replay rejection, invalid preflight, competing lease, wrong baseline, modeled apply/startup/verification/cancellation failure, and restoration failure.

## Unclosed acceptance gates

Require separately reviewed administrator-controlled fixed-scope mechanism and trusted owner decision and metadata handoff; durable approval consumption, host-wide lease ownership and recovery, exact immutable evidence consumption, baseline/Compose/image and rollback target verification; isolated real failure and cancellation rehearsal (including process loss and uncertain mutation), secure authenticated health, assets and continuity evidence, explicit activation decision. No generic remote shell or unattended deploy. Existing clinical, security, WEB-01, OFF, V16/V18, E06, P04/P05 and production gates remain open. No real data, intake, clinic API/PWA or Boekhouding deployment.
