# JDC-P06-STG-001 — STRATO restricted synthetic staging preparation

Date: 2026-12-25 | Status: PROPOSED / NOT DEPLOYED
Target: janaki-dev.sannasoft.com (temporary hostname; SannaSoft domain verified in STRATO PowerWeb, subdomain not listed; no DNS modifications).
Baseline: develop @ cbf147328399a53bbac5b7fdd1383d981ea0cada (PR #11 merge); push CI 51841198293 reported completed/success.
Owner selected STRATO and approved the seven-step preparation sequence. This does not constitute a release or DNS change approval: step 6 remains a distinct gate. Read-only VPS/STRATO inventory completed with owner approval; no infrastructure changes, purchase, provisioning, credentials or activation performed.

## 1. Scope and source reconciliation
P06 WP01–WP07 standalone synthetic slice is already merged conditionally. WP02/06 partial; WP08/R9 held. PR #11 adds rendered preview regression coverage. Keep the existing application and existing CI gates untouched; isolated rehearsal is a separate additive CI workflow. Production-like runtime below is a restricted *preview*, not a production release. The code at src/Janaki.Public.Web/Infrastructure/PublicPersistence.cs allows fixture persistence only in Development/Testing and only with a local approved connection; all other environments use the unavailable repository. Do not bypass these guards. In Staging the request form is disabled; the website can be navigated, but no requests are stored. No clinic API, bridge, database or credentials are needed or permitted for this initial preview.

## 2. Domain-independent configuration
- Use Staging as the ASP.NET Core environment. Keep the hostname in the separately managed reverse proxy/DNS configuration; no hardcoded application hostname.
- Existing Razor layout uses local paths; synthetic preview notice, noindex/nofollow metadata and response headers already exist. Preserve them.
- No PublicSynthetic connection string, ConnectionStrings variables, provider keys, external services, clinical data or intake. No real clinic factual content pending WEB-01.
- Future domain migration changes only authorized DNS/proxy/certificate and associated environment-specific values; reverify all links, assets, access control, TLS and redirect behavior. Production content/SEO/intake is separate approval.

## 3. Revised staging design (review only)
The existing deploy/docker-compose.yml is local/CI-only; do not transfer it to STRATO. The existing Caddy is containerized, so the earlier host-loopback proposal is superseded. Proposed live arrangement: a dedicated internal Docker network containing only the existing proxy and Janaki public preview. The application must have no host port, no DB, no clinic services, no deployment credentials and no persistent volumes. The existing Caddy's other connections remain unchanged. Review the existing Caddy configuration and management workflow, network names and rollback path before any modification; do not use an ad-hoc live container command to attach the network.

```yaml
# candidate only — dedicated network must be explicitly approved and provisioned
name: janaki-public-preview
services:
  public-web:
    image: ${JANAKI_PUBLIC_IMAGE:?Supply independently verified immutable public artifact}
    environment:
      ASPNETCORE_ENVIRONMENT: Staging
      ASPNETCORE_URLS: http://+:8081
    networks:
      preview:
        aliases:
          - janaki-public-preview
    restart: unless-stopped
    mem_limit: 512m
    security_opt:
      - no-new-privileges:true
    cap_drop:
      - ALL
networks:
  preview:
    external: true
    name: ${JANAKI_PREVIEW_NETWORK:?Supply approved dedicated internal network}
```

512 MiB is a provisional preview limit, not a validated production capacity. No public backend port. The Caddy route must enforce reviewer authentication before proxying to the isolated alias and use trusted publicly valid TLS on the final temporary hostname. Keep all secrets/hashes outside Git and existing provider configuration changes behind the owner gate. Preserve immutable image identity; CI image is only for verification and not a published deployment artifact.

Separate isolated CI rehearsal: a disposable Caddy and public image built from the exact candidate; internal Docker network, proxy bound only to runner loopback, synthetic one-use reviewer access, internal TLS with explicitly trusted test CA, no provider/remote access; check authentication, six routes, noindex/no-store, disabled request intake, no direct app port, memory limit and disposable cleanup. Caddy tag is a rehearsal dependency, not an accepted live artifact; record resolved image digest. Existing build/security gates remain untouched. Rehearsal success must be evidenced before any live approval.

## 4. STRATO inventory and TLS preparation (2026-12-25)
Verified via STRATO account and already-authenticated provider remote console (read-only):
- VPS Linux M, Ubuntu 26.04, running; 2 cores, 4 GB assigned RAM, 120 GB assigned disk. Snapshot: 3852 MiB usable, 1482 MiB used, 2369 MiB available, no swap; root filesystem 116 GiB, 17 GiB used, 100 GiB available, 14% used. Load 0.60/0.30/0.21, uptime 12 days. These are point-in-time values, not capacity/load acceptance.
- Docker and Compose present. Eleven running containers include main website, assist, rescue, bookkeeping app/database, DevOps Manager services, and containerized Caddy. Caddy already serves the host HTTP/HTTPS ingress. Preserve all services. Do not copy their credentials, configuration or data into this repository.
- STRATO PowerWeb domain list confirms sannasoft.com; SSL not active in that package, no Janaki subdomain listed. This is not a public TLS/DNS test. Use a separately approved subdomain-only DNS change; leave apex, www, mail and unrelated records untouched. Actual hostname/TLS and DNS behavior require verification after a separate approval.
- VPS looks plausible for restricted DB-free preview only; no recommendation for clinical production on this shared host. Recheck resources and actual preview load before activation. Exact proxy config/change mechanism, collision checks, immutable artifact transfer, approved reviewer credentials, current DNS values, backup and rollback remain open.
- No changes were made to provider, server, DNS or existing containers during inspection.

## 5. Verification matrix
| Check | Evidence now | Required before activation |
|---|---|---|
| Exact baseline CI | 51841198293 success | New candidate CI and review, no weakening existing gates |
| Domain independence | Source inspection: relative paths and existing preview metadata | Render six routes through proposed proxy hostname |
| Runtime isolation | Source inspection: Staging repository unavailable | Rehearse exact image, confirm no clinic services/DB/credentials, disabled requests |
| Docker sample | Draft only | Compose validation + isolated execution and health check |
| Access control/TLS | Design only | Authenticated load; unauthenticated denial; valid TLS; direct port unreachable |
| Response behavior | Existing code inspected | Verify /health and approved routes; noindex/no-store; synthetic notice |
| UX/manual checks | Prior bounded evidence, not final WCAG | Keyboard, manual auditory screen reader, mobile widths, actual TLS/network performance |
| Rollback | Checklist | Prove reversible removal of preview service/vhost; verify existing domains unaffected |
| Final intake/clinic bridge | HOLD | Explicit later gates; not part of this preview |

## 6. Separate owner decision
Obtain review of this branch and exact CI. Confirm actual STRATO VPS and target proxy after read-only inventory; review artifact identity, deployment evidence, access-control and rollback plan. Obtain explicit restricted staging deployment/DNS/SSL authorization before any remote change. No authorization for real data, real clinic facts, appointment intake, bridge, production credentials or merge to main.

## 7. Activation after gate 6
Only with separate approval and an accepted rehearsal: apply isolated preview deployment and its dedicated DNS/TLS configuration via approved change window; verify owner access, preview notice, unauthenticated denial, no exposed database and no impact on other sites. Record actual evidence and rollback on failure. Do not mark activation complete until independently verified.

## Preserved project gates
P03 conditional 5/8; E06 specialist decision; P03 WP06-AT-04/full WP06-AT-12; V16/V18; WEB-01; manual auditory screen reader; real media/TLS performance; WP08/R9; OP-02; OFF-02/OFF-05; production KMS/restore and breached-password screening; P04 D01–D06/D08; P05 B01–B10; all other outstanding gates. This preparation grants no acceptance or waiver and does not change SS-STD-001 or ADRs.
