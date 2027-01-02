# STRATO Shared-Server Staging Runbook

Status: **Preparation Only — Not Deployed.**  
Scope: Running the synthetic-only Janaki Dental staging stack (`clinic-api`, `public-web`, `clinic-db`, `public-db`) on a shared STRATO Linux VPS that already runs its own containerized Caddy on host ports `80` and `443`.

> **Important boundaries:**
> - **Synthetic data only.** Never enter real patient records, real personal data, or production credentials.
> - **Do not touch existing services.** Leave the existing `janaki-public-preview` Compose project (`JDC-CD-001`) and all other live containers, volumes, DNS records, and Caddy vhosts untouched.
> - **Every step that modifies the server is marked `NEEDS OWNER APPROVAL`.** Do not execute any marked step without explicit owner approval for the change window.
> - **No project gate is accepted by this runbook.** `E06`, `OP-02`, `WEB-01`, `R9`, `V16`, `V18`, and `P07` remain open.

---

## Provisional Memory Budget

Based on the 2026-12-25 read-only server snapshot (2 cores, 4 GB RAM, ~2,369 MiB available, 0 swap, 11 running containers), `deploy/strato-vps/docker-compose.shared-proxy.yml` applies the following **provisional** memory limits (for synthetic staging trial only; not validated production capacity):

| Service | Provisional `mem_limit` | Role |
|---|---|---|
| `clinic-api` | `512m` | `.NET 10` API + Blazor WASM static shell + Data Protection |
| `clinic-db` | `384m` | PostgreSQL 18 (6 clinic schemas + `btree_gist`) |
| `public-web` | `256m` | `.NET 10` Razor Pages public site |
| `public-db` | `256m` | PostgreSQL 18 (public request inbox) |
| **Total cap** | **1,408 MiB (~1.38 GiB)** | Leaves ~961 MiB headroom for existing services, Caddy, and OS buffers (no swap). |

If the read-only check in Step 1 shows less than ~1.8 GiB available RAM, **stop and report** before starting the stack.

---

## 1. Read-Only Pre-Checks (No Server Changes)

Run these read-only commands on `<vps-host>` first and record the output before requesting approval for any server change:

```bash
# 1a. Free memory, swap, and disk space
free -m
swapon --show
df -h /

# 1b. Running containers and their resource usage
docker ps --format 'table {{.Names}}\t{{.Image}}\t{{.Status}}\t{{.Ports}}'
docker stats --no-stream --format 'table {{.Name}}\t{{.MemUsage}}\t{{.MemPerc}}'

# 1c. Host listening ports (confirm existing Caddy owns 80/443)
ss -tulpn | grep -E ':(80|443|5432|8080|8081)\b' || true

# 1d. Existing Docker networks (confirm no name collision with your planned proxy network)
docker network ls

# 1e. Existing Caddy container details (note its exact container name and Caddyfile bind-mount path)
docker inspect <existing-caddy-container> \
  --format 'Mounts={{range .Mounts}}{{.Source}}:{{.Destination}} {{end}} Networks={{range $k,$v := .NetworkSettings.Networks}}{{$k}} {{end}}'
```

Verify that:
- `80` and `443` are owned by `<existing-caddy-container>` (and will remain untouched).
- `janaki-public-preview` and all other live containers are healthy.
- Sufficient free memory (~1.8 GiB+ available) and disk space exist.

---

## 2. Build or Transfer Approved Images and Record Digests

> **NEEDS OWNER APPROVAL** (when transferring/loading images onto `<vps-host>`).

Choose **one** of the two methods below from the exact owner-approved Git commit (`<approved-commit-sha>`):

### Option A — Build on a trusted workstation and transfer archives (recommended on a 4 GB RAM VPS)

On your local workstation (at `<approved-commit-sha>`):

```bash
git rev-parse HEAD
docker build --platform linux/amd64 -f deploy/Dockerfile.clinic -t janaki-clinic-api:<approved-tag> .
docker build --platform linux/amd64 -f deploy/Dockerfile.public -t janaki-public-web:<approved-tag> .

# Record local image IDs before export
docker image inspect --format '{{.RepoTags}} {{.Id}}' \
  janaki-clinic-api:<approved-tag> janaki-public-web:<approved-tag>

# Export and checksum
docker save janaki-clinic-api:<approved-tag> | gzip -n > janaki-clinic-api.tar.gz
docker save janaki-public-web:<approved-tag> | gzip -n > janaki-public-web.tar.gz
sha256sum janaki-clinic-api.tar.gz janaki-public-web.tar.gz > SHA256SUMS
```

Transfer `janaki-clinic-api.tar.gz`, `janaki-public-web.tar.gz`, and `SHA256SUMS` to a private staging directory on `<vps-host>`, then verify and load:

```bash
sha256sum -c SHA256SUMS
gunzip -c janaki-clinic-api.tar.gz | docker load
gunzip -c janaki-public-web.tar.gz | docker load
```

### Option B — Build directly on `<vps-host>` (only if free memory/CPU allows)

```bash
git rev-parse HEAD
docker build -f deploy/Dockerfile.clinic -t janaki-clinic-api:<approved-tag> .
docker build -f deploy/Dockerfile.public -t janaki-public-web:<approved-tag> .
```

### Record exact digests (mandatory for both options)

```bash
docker image inspect --format '{{.RepoTags}} ID={{.Id}} RepoDigests={{.RepoDigests}}' \
  janaki-clinic-api:<approved-tag> \
  janaki-public-web:<approved-tag> \
  postgres:18-alpine
```

Save the exact `HEAD` commit SHA, `SHA256SUMS`, and image `ID` values in your change-window log.

---

## 3. Prepare `.env` and Dedicated Proxy Network

> **NEEDS OWNER APPROVAL** (creating the Docker network, attaching `<existing-caddy-container>`, and creating `.env` on `<vps-host>`).

1. Create a **dedicated** external Docker network that will contain **only** `<existing-caddy-container>`, `clinic-api`, and `public-web` (never attach any other container to this network, because `clinic-api` trusts `X-Forwarded-Proto` from it):
   ```bash
   docker network create janaki-staging-proxy
   docker network connect janaki-staging-proxy <existing-caddy-container>
   ```
   *(If the existing Caddy is managed by its own Compose file, add `janaki-staging-proxy` as an external network in that Compose file instead of an ad-hoc `network connect`, so the attachment survives container recreations.)*

2. In `deploy/strato-vps/`, create `.env` with `chmod 600`:
   ```bash
   cp .env.example .env
   chmod 600 .env
   ```
   Populate `.env` with:
   - `PUBLIC_DOMAIN=<staging-public-domain>`
   - `JANAKI_CLINIC_IMAGE=janaki-clinic-api:<approved-tag>`
   - `JANAKI_PUBLIC_IMAGE=janaki-public-web:<approved-tag>`
   - `POSTGRES_IMAGE=postgres:18-alpine`
   - `ASPNETCORE_ENVIRONMENT=Staging`
   - `SHARED_PROXY_NETWORK=janaki-staging-proxy`
   - Four distinct high-entropy DB passwords (`openssl rand -hex 32` for each) and a one-time `JANAKI_BOOTSTRAP_TOKEN` (`openssl rand -hex 32`).
   - Do **not** set `CADDY_IMAGE`, `ACME_EMAIL`, or create a local `./Caddyfile` in `deploy/strato-vps/`.

3. Run the shared-mode preflight check and Compose validation (read-only):
   ```bash
   cd deploy/strato-vps
   ./preflight-check.sh --shared
   docker compose -f docker-compose.strato.yml -f docker-compose.shared-proxy.yml config --quiet
   ```

---

## 4. Back Up, Validate, and Reload Existing Caddy (Without Restarting)

> **NEEDS OWNER APPROVAL** (modifying and reloading the existing host Caddy configuration).

1. Generate a strong reviewer password and its bcrypt hash (keep the plaintext password out of shell history and Git):
   ```bash
   docker run --rm caddy:2.9-alpine caddy hash-password --plaintext '<reviewer-password>'
   ```

2. Back up the existing Caddyfile with a timestamp:
   ```bash
   cp -a <path-to-existing-Caddyfile> "<path-to-existing-Caddyfile>.bak.$(date -u +%Y%m%dT%H%M%SZ)"
   ```

3. Append (or `import`) the routes from `deploy/strato-vps/Caddyfile.shared-proxy.example` into `<path-to-existing-Caddyfile>`:
   - Replace `staging-public.example.com` with `<staging-public-domain>`.
   - Replace `staging-clinic.example.com` with `<staging-clinic-domain>`.
   - Replace `REPLACE_WITH_CADDY_BCRYPT_HASH` with the hash generated above.
   - Leave all existing site blocks (including `janaki-public-preview` and other live sites) completely unchanged.

4. Validate the updated Caddyfile inside `<existing-caddy-container>` **before** reloading:
   ```bash
   docker exec <existing-caddy-container> caddy validate --config /etc/caddy/Caddyfile
   ```
   If validation fails, restore the backup immediately and stop.

5. Reload Caddy **without restarting** the container (zero-downtime reload for existing sites):
   ```bash
   docker exec <existing-caddy-container> caddy reload --config /etc/caddy/Caddyfile --force
   ```

> **Note on Clinic PWA & Service Worker behind HTTP Basic Auth:**  
> Standard browser tabs work behind Caddy `basic_auth` for the clinic UI and `/api/v1/*`. However, `<link rel="manifest">` omits credentials by default (returning HTTP `401` for `manifest.webmanifest`), and installed standalone PWAs / background service-worker updates (especially on mobile/WebKit) do not reliably persist Basic Auth. For installed-PWA or offline/service-worker trials, replace `basic_auth` on `<staging-clinic-domain>` with a VPN/IP allowlist or a cookie-based `forward_auth` gate.

---

## 5. Start Stack, Bootstrap Owner, Remove Token, and Verify

> **NEEDS OWNER APPROVAL** (starting containers and bootstrapping the initial synthetic owner).

1. Start the four staging services (project `caddy` will **not** start):
   ```bash
   cd deploy/strato-vps
   docker compose -f docker-compose.strato.yml -f docker-compose.shared-proxy.yml up -d --no-build --wait
   ```

2. Confirm only 4 Janaki containers are running and **zero** host ports are published:
   ```bash
   docker compose -f docker-compose.strato.yml -f docker-compose.shared-proxy.yml ps
   ```

3. Verify unauthenticated access is refused (`401`) and authenticated HTTPS works (`200`; `-u reviewer` prompts interactively so the password never appears on the command line):
   ```bash
   curl -sS -o /dev/null -w '%{http_code}\n' "https://<staging-public-domain>/health"   # expect 401
   curl -sS -o /dev/null -w '%{http_code}\n' "https://<staging-clinic-domain>/health"   # expect 401
   curl -fsS -u reviewer "https://<staging-public-domain>/health"
   curl -fsS -u reviewer "https://<staging-clinic-domain>/health"
   ```

4. Create the first synthetic owner once using `bootstrap-owner.sh` (pass Basic Auth via a temporary `chmod 600` `.curlrc` so the reviewer password is not on the command line):
   ```bash
   TMP_CURL_HOME="$(mktemp -d)"
   printf 'user = "reviewer:<reviewer-password>"\n' > "${TMP_CURL_HOME}/.curlrc"
   chmod 600 "${TMP_CURL_HOME}/.curlrc"

   CURL_HOME="${TMP_CURL_HOME}" \
   CLINIC_BASE_URL="https://<staging-clinic-domain>" \
   JANAKI_BOOTSTRAP_TOKEN="<token-from-.env>" \
   OWNER_USERNAME="staging.owner" \
   OWNER_DISPLAY_NAME="Staging Owner" \
   OWNER_INITIAL_PASSWORD="<strong-synthetic-password>" \
   ./bootstrap-owner.sh

   rm -rf "${TMP_CURL_HOME}"
   ```
   Store the returned TOTP secret and recovery codes in your offline password manager.

5. **Remove `JANAKI_BOOTSTRAP_TOKEN` from `.env` and recreate `clinic-api`** (a running container keeps its old environment until recreated):
   ```bash
   # Edit .env to set JANAKI_BOOTSTRAP_TOKEN= (empty) or remove the line, then:
   docker compose -f docker-compose.strato.yml -f docker-compose.shared-proxy.yml up -d --no-build --wait clinic-api
   ```

6. Verify staff sign-in in a browser at `https://<staging-clinic-domain>/` (pass reviewer Basic Auth, then sign in with the synthetic owner username, password, device credential, and TOTP code) and confirm:
   - `/api/v1/auth/me` returns `200` with `Cache-Control: no-store, no-cache, must-revalidate` and `Pragma: no-cache`.
   - Security headers (`Strict-Transport-Security`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`) are present on both staging domains.
   - Existing host sites (`https://<existing-site-domain>/`) remain healthy and unaffected.
   - Memory usage (`free -m` and `docker stats --no-stream`) stays comfortably within available RAM.

---

## 6. Rollback (Leaving All Other Sites Untouched)

> **NEEDS OWNER APPROVAL** (stopping staging containers and restoring the previous Caddy configuration).

> **WARNING — DATA LOSS:**  
> **`docker compose ... down -v` permanently deletes the staging PostgreSQL volumes (`clinic-db-data`, `public-db-data`) and Data Protection keys (`clinic-dpkeys`).**  
> Use `down` (without `-v`) to stop containers while preserving staging databases. Only add `-v` if you explicitly intend to wipe all synthetic staging data.

1. Restore the backed-up Caddyfile, validate it, and reload `<existing-caddy-container>` without restarting:
   ```bash
   cp -a "<path-to-existing-Caddyfile>.bak.<timestamp>" <path-to-existing-Caddyfile>
   docker exec <existing-caddy-container> caddy validate --config /etc/caddy/Caddyfile
   docker exec <existing-caddy-container> caddy reload --config /etc/caddy/Caddyfile --force
   ```

2. Stop and remove only the Janaki staging containers (preserving staging volumes):
   ```bash
   cd deploy/strato-vps
   docker compose -f docker-compose.strato.yml -f docker-compose.shared-proxy.yml down
   ```
   *(If wiping all synthetic staging databases is explicitly approved, run `down -v` instead.)*

3. Optionally detach `<existing-caddy-container>` from `janaki-staging-proxy` and remove the empty network (only if no other container uses it):
   ```bash
   docker network disconnect janaki-staging-proxy <existing-caddy-container>
   docker network rm janaki-staging-proxy
   ```

4. Confirm all existing sites and containers still work:
   ```bash
   docker ps --format 'table {{.Names}}\t{{.Status}}'
   curl -fsSI "https://<existing-site-domain>/"
   free -m
   ```
