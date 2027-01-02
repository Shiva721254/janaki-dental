# Janaki Dental — STRATO VPS Deployment & Readiness Guide

Status: **Blueprint / Pre-Launch Readiness Only** (no live STRATO provisioning, DNS changes, or production deployment authorized here).

## Why STRATO PowerWeb + STRATO Linux VPS

| Layer | STRATO Product | Role |
|---|---|---|
| **Domain & DNS** | **STRATO PowerWeb** | Shared PHP/static hosting cannot run `.NET 10`, Docker, or PostgreSQL 18. PowerWeb is used strictly to manage **DNS records** (`A` / `AAAA` for `<domain>` and `clinic.<domain>` pointing to the VPS IP). Leave unrelated apex, `www`, and mail (`MX`/`TXT`) records untouched unless explicitly approved. |
| **Application & Data Runtime** | **STRATO Linux VPS** | Runs Docker Compose with Caddy (automatic Let's Encrypt HTTPS on `80`/`443`), `.NET 10` containers (`public-web` Razor Pages and `clinic-api` Blazor WASM PWA + `/api/v1/*`), and two physically separate PostgreSQL 18 instances (`public-db` and `clinic-db`, preserving **ADR-04**). |

> **Shared-host mode (`docker-compose.shared-proxy.yml`):** If the target STRATO VPS already runs a host-level containerized Caddy binding ports `80`/`443`, do **not** start a second Caddy container. Use the shared-proxy override instead:
> - `docker compose -f docker-compose.strato.yml -f docker-compose.shared-proxy.yml up -d`
> - `caddy` is placed in the `standalone-caddy` profile so it never starts and no service publishes a host port.
> - Two separate external networks keep `public-web` isolated from `clinic-api`: `public-web` (alias `janaki-staging-public`) joins only `public-net` and `SHARED_PROXY_PUBLIC_NETWORK`; `clinic-api` (alias `janaki-staging-clinic`) joins only `clinic-net` and `SHARED_PROXY_CLINIC_NETWORK`; neither stays on `clinic-proxy-net` or `public-proxy-net`. Only the existing host Caddy joins both external networks. Both databases stay strictly on their internal networks.
> - Provisional memory limits are applied (`clinic-api: 512m`, `public-web: 256m`, `clinic-db: 384m`, `public-db: 256m`; total `1,408 MiB`, not validated production capacity).
> - Validate `.env` with `./preflight-check.sh --shared` (requires two distinct `SHARED_PROXY_PUBLIC_NETWORK` and `SHARED_PROXY_CLINIC_NETWORK` values; does not require `CADDY_IMAGE`, `ACME_EMAIL`, or a local `Caddyfile`).
> - Use `Caddyfile.shared-proxy.example` as the route snippet for the existing Caddy, and follow `docs/STRATO-STAGING-RUNBOOK.md` for manual execution, owner approval gates, and rollback.

## Stack Isolation (`docker-compose.strato.yml`)

| Service | Port(s) | Networks | Persistent Volumes | Notes |
|---|---|---|---|---|
| `caddy` | `80/tcp`, `443/tcp`, `443/udp` | `clinic-proxy-net`, `public-proxy-net` | `caddy-data`, `caddy-config` | Only host-published service and only service on both proxy networks; terminates TLS and adds `Strict-Transport-Security`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`. |
| `public-web` | internal `8081` (no host port) | `public-net`, `public-proxy-net` | none | Razor Pages public website; cannot reach `clinic-db` or `clinic-api`. |
| `clinic-api` | internal `8080` (no host port) | `clinic-net`, `clinic-proxy-net` | `clinic-dpkeys` | Serves Blazor WASM PWA + `/api/v1/*`; emits `Cache-Control: no-store, no-cache, must-revalidate` and `Pragma: no-cache` on `/api/*`. |
| `public-db` | internal `5432` (no host port) | `public-net` (`internal: true`) | `public-db-data` | Separate PostgreSQL 18 instance for public website (`ADR-04`). |
| `clinic-db` | internal `5432` (no host port) | `clinic-net` (`internal: true`) | `clinic-db-data` | Separate PostgreSQL 18 instance initialized with all 6 module schemas (`patients`, `appointments`, `clinical`, `billing`, `catalogue`, `access`) and `btree_gist`. |

## Step-by-Step Pre-Launch Checklist

### 1. Environment & Secret Setup (VPS only — never commit to Git)
1. Copy templates on the VPS:
   ```bash
   cp .env.example .env && chmod 600 .env
   cp Caddyfile.example Caddyfile
   ```
2. Populate `.env` with approved domain names (`PUBLIC_DOMAIN`, `CLINIC_DOMAIN`), `ACME_EMAIL`, pinned image digests, and freshly generated high-entropy passwords for all four database roles (`CLINIC_DB_MIGRATOR_PASSWORD`, `CLINIC_DB_APP_PASSWORD`, `PUBLIC_DB_MIGRATOR_PASSWORD`, `PUBLIC_DB_APP_PASSWORD`).
3. Generate each password with `openssl rand -hex 32`. On the first start, `set-app-role-password.sh` gives the two application roles the passwords from `.env` and disables the synthetic dev passwords. This happens only on an empty volume; to change a password later, use `ALTER ROLE` and update `.env`.
4. If a first start fails halfway, the database volume is incomplete even when the container later reports healthy. With synthetic data only, remove it with `docker compose -f docker-compose.strato.yml down -v` before trying again. **This deletes all data in the stack.**

### 2. Immutable Image Build & Compose Validation
1. Build and tag images from the approved commit (or pull signed/digest-pinned artifacts from the approved registry):
   ```bash
   docker compose -f docker-compose.strato.yml config --quiet
   docker compose -f docker-compose.strato.yml build
   ```
2. Record exact image SHA-256 digests and verify `public-web` and `clinic-api` publish **zero** host ports.

### 3. PostgreSQL 18 Backup & Restore Drill
1. Take logical backups of both databases separately using their respective migrator credentials:
   ```bash
   docker compose -f docker-compose.strato.yml exec -T clinic-db \
     pg_dump -U "$CLINIC_DB_MIGRATOR_USER" -d "$CLINIC_DB_NAME" -Fc > clinic-backup.dump
   docker compose -f docker-compose.strato.yml exec -T public-db \
     pg_dump -U "$PUBLIC_DB_MIGRATOR_USER" -d "$PUBLIC_DB_NAME" -Fc > public-backup.dump
   ```
2. Restore into a disposable PostgreSQL 18 container (`pg_restore`) and verify:
   - All 6 clinic schemas (`patients`, `appointments`, `clinical`, `billing`, `catalogue`, `access`) and tables exist.
   - `btree_gist` active chair overlap exclusion constraint (`excl_appointment_active_chair_overlap`) rejects overlapping active bookings.
   - `janaki_clinic_app` retains least-privilege grants (no `DELETE`/`TRUNCATE` on append-only or audited tables).
   - `clinic-dpkeys` volume backup/restore is documented and tested alongside DB backups.

### 4. Pre-Production Gates (Mandatory Before Go-Live)
- [ ] Explicit owner written authorization for DNS (`A`/`AAAA`) changes in STRATO PowerWeb, VPS provisioning, and TLS activation.
- [ ] Synthetic-only staging rehearsal completed and evidenced (see `docs/JDC-P06-STG-001-STRATO-STAGING-PREPARATION.md`).
- [ ] Verified TLS certificate issuance, HTTP->HTTPS redirect, strict security headers, and `Cache-Control: no-store` on `/api/*`.
- [ ] Confirmed direct access to `8080`, `8081`, and `5432` is blocked from the public internet (firewall + Docker internal networks).
- [ ] All outstanding project gates in `PROJECT_STATE.md` cleared before any real patient data or production credentials are introduced.


## Temporary Staging (`nonprofessionals.nl`) → Production Cutover (`janakidental.com`)

1. **DNS in STRATO PowerWeb (temporary staging):**
   - Point `nonprofessionals.nl` (`A`/`AAAA`) and `clinic.nonprofessionals.nl` (`A`/`AAAA`) to your STRATO Linux VPS IP.
2. **Start staging on STRATO Linux VPS:**
   - Copy `staging-nonprofessionals.env.example` → `.env`, fill in strong unique passwords and `ACME_EMAIL`, keep `CLINIC_SITE_ALLOW_INDEXING=false` (ensures `noindex,nofollow` and `/sitemap.xml` 404 on the temporary domain).
   - Copy `Caddyfile.example` → `Caddyfile`, run `./preflight-check.sh`, then `docker compose -f docker-compose.strato.yml up -d`.
   - Caddy automatically issues Let's Encrypt HTTPS certificates for `https://nonprofessionals.nl` and `https://clinic.nonprofessionals.nl`.
   - Create the first owner once with `./bootstrap-owner.sh`. Then remove `JANAKI_BOOTSTRAP_TOKEN` from `.env` and run `docker compose -f docker-compose.strato.yml up -d clinic-api`.
3. **Zero-code cutover when `janakidental.com` is ready:**
   - Point `janakidental.com` and `clinic.janakidental.com` DNS in STRATO PowerWeb to the same STRATO Linux VPS IP.
   - Update 2 lines in `.env`:
     - `PUBLIC_DOMAIN=janakidental.com`
     - `CLINIC_DOMAIN=clinic.janakidental.com`
   - Set `CLINIC_SITE_ALLOW_INDEXING=true` only after real clinic content is verified, then run `docker compose -f docker-compose.strato.yml up -d --force-recreate caddy public-web`.
