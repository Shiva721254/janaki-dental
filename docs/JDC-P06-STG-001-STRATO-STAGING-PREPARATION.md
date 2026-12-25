# JDC-P06-STG-001 — STRATO restricted synthetic staging preparation

Date: 2026-12-25 | Status: PROPOSED / NOT DEPLOYED
Target: janaki-dev.sannasoft.com (temporary hostname; ownership/DNS not verified).
Baseline: develop @ cbf147328399a53bbac5b7fdd1383d981ea0cada (PR #11 merge); push CI 51841198293 reported completed/success.
Owner selected STRATO and approved the seven-step preparation sequence. This does not constitute a release or DNS change approval: step 6 remains a distinct gate. No infrastructure access, purchase, provisioning or credentials requested or performed.

## 1. Scope and source reconciliation
P06 WP01–WP07 standalone synthetic slice is already merged conditionally. WP02/06 partial; WP08/R9 held. PR #11 adds rendered preview regression coverage. Keep the existing application and CI untouched. Production-like runtime below is a restricted *preview*, not a production release. The code at src/Janaki.Public.Web/Infrastructure/PublicPersistence.cs allows fixture persistence only in Development/Testing and only with a local approved connection; all other environments use the unavailable repository. Do not bypass these guards. In Staging the request form is disabled; the website can be navigated, but no requests are stored. No clinic API, bridge, database or credentials are needed or permitted for this initial preview.

## 2. Domain-independent configuration
- Use Staging as the ASP.NET Core environment. Keep the hostname in the separately managed reverse proxy/DNS configuration; no hardcoded application hostname.
- Existing Razor layout uses local paths; synthetic preview notice, noindex/nofollow metadata and response headers already exist. Preserve them.
- No PublicSynthetic connection string, ConnectionStrings variables, provider keys, external services, clinical data or intake. No real clinic factual content pending WEB-01.
- Future domain migration changes only authorized DNS/proxy/certificate and associated environment-specific values; reverify all links, assets, access control, TLS and redirect behavior. Production content/SEO/intake is separate approval.

## 3. Proposed Docker Compose configuration (review sample only)
Existing deploy/docker-compose.yml is explicitly local/CI-only, contains both clinic and public services and synthetic credentials; do NOT transfer it to STRATO. Use a dedicated standalone project with a reviewed immutable public artifact built from the approved exact revision. CI currently builds for verification only, not publication; artifact provenance, transfer route and deployment approval remain pending.

```yaml
# candidate only — not installed or tested
name: janaki-public-preview
services:
  public-web:
    image: ${JANAKI_PUBLIC_IMAGE:?Supply independently verified immutable public artifact}
    environment:
      ASPNETCORE_ENVIRONMENT: Staging
      ASPNETCORE_URLS: http://+:8081
    ports:
      - "127.0.0.1:${JANAKI_PREVIEW_PORT:?Allocate unused loopback port}:8081"
    restart: unless-stopped
    security_opt:
      - no-new-privileges:true
    cap_drop:
      - ALL
```

This draft assumes a host-based reverse proxy; if STRATO has a containerized proxy, revise network binding design before deployment instead of exposing an app port publicly. Require a verified digest or equivalent immutable image evidence, not a floating tag. Confirm actual runtime permissions, restart behavior, memory limits, log retention and port availability in the isolated rehearsal. Existing Dockerfile uses non-root APP_UID. No database or persistent volume. Ephemeral data protection keys intentionally remain unchanged; no real form processing or persistent sessions. No automated deploy workflow.

## 4. STRATO and TLS preparation (no provider modifications)
Required read-only inventory after separate authorization/access: which existing VPS; OS and supported Docker/Compose; proxy type and version; active vhosts/ports, free CPU/RAM/storage; DNS control of sannasoft.com, certificate management; existing backups and change/rollback process. Do not expose credentials or unrelated tenant configurations.
- Allocate a dedicated isolated service and loopback port with no collision. Keep all existing vhosts and services unchanged.
- Create a dedicated vhost for janaki-dev.sannasoft.com, route only to the preview service, enforce HTTPS and authenticated access before forwarding any request; no anonymous preview, no public direct backend address.
- Keep access credentials outside source, preferably via existing approved access-control mechanism; no plaintext credential in logs, tickets or CI.
- Preserve noindex headers and synthetic-only notices. Restrict access to approved reviewers and do not use noindex as access control.
- Select DNS record type and certificate process only after inventory. Do not change apex/www, mail records or other domains.
- Record intended and previous DNS values, backup proxy configuration, confirm rollback and verify existing services before/after any future change.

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
