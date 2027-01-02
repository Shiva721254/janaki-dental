# STRATO Shared-Server Staging Runbook

Status: **Preparation Only — Not Deployed.**  
Scope: Running the synthetic-only Janaki Dental staging stack (`clinic-api`, `public-web`, `clinic-db`, `public-db`) on a shared STRATO Linux VPS that already runs its own containerized Caddy on host ports `80` and `443`.

> **Important boundaries:**
> - **Synthetic data only.** Never enter real patient records, real personal data, or production credentials.
> - **Do not touch existing services.** Leave the existing `janaki-public-preview` Compose project (`JDC-CD-001`) and all other live containers, volumes, DNS records, and Caddy vhosts untouched.
> - **Two separate external proxy networks are mandatory.** `public-web` joins only `SHARED_PROXY_PUBLIC_NETWORK` and `clinic-api` joins only `SHARED_PROXY_CLINIC_NETWORK`; only the existing host Caddy joins both. `public-web` must never be able to reach `clinic-api`.
> - **Every step that modifies the server or DNS is marked `NEEDS OWNER APPROVAL`.** Do not execute any marked step without explicit owner approval for the change window.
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

# 1d. Existing Docker networks (confirm no name collision with your two planned proxy networks)
docker network ls

# 1e. Existing Caddy container details (note its exact container name and Caddyfile bind-mount path)
docker inspect <existing-caddy-container> \
  --format 'Mounts={{range .Mounts}}{{.Source}}:{{.Destination}} {{end}} Networks={{range $k,$v := .NetworkSettings.Networks}}{{$k}} {{end}}'

# 1f. Name-collision check: confirm the existing Caddyfile does NOT proxy to plain `public-web` or `clinic-api`
# Compose also registers the plain service names `public-web` and `clinic-api` on external networks,
# and `janaki-public-preview` also has a service named `public-web`.
docker exec <existing-caddy-container> \
  grep -En 'reverse_proxy[[:space:]]+(http://)?(public-web|clinic-api)\b' /etc/caddy/Caddyfile || true
```

Verify that:
- `80` and `443` are owned by `<existing-caddy-container>` (and will remain untouched).
- `janaki-public-preview` and all other live containers are healthy.
- Sufficient free memory (~1.8 GiB+ available) and disk space exist.
- Step `1f` returns **no matches**. If any existing route proxies to plain `public-web` or `clinic-api`, **stop and report** before connecting new networks (existing routes must use unique aliases such as `janaki-public-preview`, and this staging stack uses `janaki-staging-public` and `janaki-staging-clinic`).

---

## 2. Bring the Approved Commit Files and Images to the Server, and Record Digests

> **NEEDS OWNER APPROVAL** (when transferring files or loading images onto `<vps-host>`).

Docker Compose needs **both** the container images **and** the Compose/SQL files from the exact owner-approved commit (`<approved-commit-sha>`): specifically `deploy/` and the four migration directories under `src/Janaki.Modules.{Patients,Catalogue,Appointments,Access}/Migrations/`.

### 2a. Place and verify the exact approved commit files on `<vps-host>`

Choose **one** of the two methods:

- **Method 1 — Git checkout on `<vps-host>`:**
  ```bash
  git fetch origin
  git checkout --detach <approved-commit-sha>
  git rev-parse HEAD          # must equal <approved-commit-sha> exactly
  git status --short          # must be clean
  ```

- **Method 2 — Verified archive from your workstation (when `<vps-host>` has no Git remote access):**
  On your workstation at `<approved-commit-sha>`:
  ```bash
  git rev-parse HEAD
  git archive --format=tar.gz -o janaki-deploy-files.tar.gz <approved-commit-sha> \
    deploy \
    src/Janaki.Modules.Patients/Migrations \
    src/Janaki.Modules.Catalogue/Migrations \
    src/Janaki.Modules.Appointments/Migrations \
    src/Janaki.Modules.Access/Migrations
  sha256sum janaki-deploy-files.tar.gz > DEPLOY_FILES.SHA256SUMS
  ```
  Transfer `janaki-deploy-files.tar.gz` and `DEPLOY_FILES.SHA256SUMS` to a clean staging directory on `<vps-host>`, verify, and extract:
  ```bash
  sha256sum -c DEPLOY_FILES.SHA256SUMS
  mkdir -p <staging-dir>
  tar -xzf janaki-deploy-files.tar.gz -C <staging-dir>
  ```

### 2b. Build or transfer the exact approved images

Choose **one** of the two methods from the same `<approved-commit-sha>`:

#### Option A — Build on a trusted workstation and transfer archives (recommended on a 4 GB RAM VPS)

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
sha256sum janaki-clinic-api.tar.gz janaki-public-web.tar.gz > IMAGES.SHA256SUMS
```

Transfer `janaki-clinic-api.tar.gz`, `janaki-public-web.tar.gz`, and `IMAGES.SHA256SUMS` to `<vps-host>`, then verify and load:

```bash
sha256sum -c IMAGES.SHA256SUMS
gunzip -c janaki-clinic-api.tar.gz | docker load
gunzip -c janaki-public-web.tar.gz | docker load
```

#### Option B — Build directly on `<vps-host>` (only if free memory/CPU allows)

```bash
git rev-parse HEAD
docker build -f deploy/Dockerfile.clinic -t janaki-clinic-api:<approved-tag> .
docker build -f deploy/Dockerfile.public -t janaki-public-web:<approved-tag> .
```

### 2c. Record exact digests (mandatory for both options)

```bash
docker image inspect --format '{{.RepoTags}} ID={{.Id}} RepoDigests={{.RepoDigests}}' \
  janaki-clinic-api:<approved-tag> \
  janaki-public-web:<approved-tag> \
  postgres:18-alpine
```

Save `<approved-commit-sha>`, the checksum files, and image `ID` values in your change-window log.

---

## 3. Prepare `.env` and Two Dedicated Proxy Networks

> **NEEDS OWNER APPROVAL** (creating the two Docker networks, attaching `<existing-caddy-container>`, and creating `.env` on `<vps-host>`).

1. Create **two separate** external Docker networks so `public-web` can never reach `clinic-api`:
   - `janaki-staging-public-proxy`: contains **only** `<existing-caddy-container>` and `public-web`.
   - `janaki-staging-clinic-proxy`: contains **only** `<existing-caddy-container>` and `clinic-api` (critical because `clinic-api` trusts `X-Forwarded-Proto` from that network).
   ```bash
   docker network create janaki-staging-public-proxy
   docker network create janaki-staging-clinic-proxy
   docker network connect janaki-staging-public-proxy <existing-caddy-container>
   docker network connect janaki-staging-clinic-proxy <existing-caddy-container>
   ```
   *(If the existing Caddy is managed by its own Compose file, add both external networks to that Compose file instead of ad-hoc `network connect` commands so the attachments survive container recreations.)*

2. In `<staging-dir>/deploy/strato-vps/`, create `.env` with `chmod 600`:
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
   - `SHARED_PROXY_PUBLIC_NETWORK=janaki-staging-public-proxy`
   - `SHARED_PROXY_CLINIC_NETWORK=janaki-staging-clinic-proxy`
   - Four distinct high-entropy DB passwords (`openssl rand -hex 32` for each) and a one-time `JANAKI_BOOTSTRAP_TOKEN` (`openssl rand -hex 32`).
   - Do **not** set `CADDY_IMAGE`, `ACME_EMAIL`, or create a local `./Caddyfile` in `deploy/strato-vps/`.

3. Run the shared-mode preflight check and Compose validation (read-only):
   ```bash
   cd <staging-dir>/deploy/strato-vps
   ./preflight-check.sh --shared
   docker compose -f docker-compose.strato.yml -f docker-compose.shared-proxy.yml config --quiet
   ```

---

## 4. Point Staging DNS to the VPS (Before Caddy Reload)

> **NEEDS OWNER APPROVAL** (DNS record changes in STRATO PowerWeb).

Both staging hostnames must resolve to `<vps-host>` **before** reloading Caddy; otherwise automatic Let's Encrypt certificate issuance will fail.

1. In STRATO PowerWeb, add or update `A` (and `AAAA` if applicable) records for `<staging-public-domain>` and `<staging-clinic-domain>` pointing to the STRATO VPS IP.
2. Leave all other DNS records (apex, `www`, `MX`/`TXT`, existing preview domains, and all unrelated subdomains) completely untouched.
3. Verify DNS propagation before proceeding to Step 5:
   ```bash
   dig +short A <staging-public-domain>
   dig +short A <staging-clinic-domain>
   ```

---

## 5. Back Up, Verify Visibility, Validate, and Reload Existing Caddy (Without Restarting)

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

4. **Confirm the edited Caddyfile is actually visible inside `<existing-caddy-container>`** before validating:
   ```bash
   docker exec <existing-caddy-container> grep -c '<staging-clinic-domain>' /etc/caddy/Caddyfile
   ```
   > **Why this check matters (single-file bind mount inode trap):** When a single file is bind-mounted into a container, an editor or `mv` that replaces the file creates a new inode on the host while the container keeps reading the old inode.  
   > **If the command above prints `0`:** write the updated content in-place to the original file (e.g. `cat <updated-Caddyfile> > <path-to-existing-Caddyfile>`, never `mv`), or — if the inode was already replaced — recreate `<existing-caddy-container>` via its own Compose file (with owner approval), then re-run the `grep -c` check until it returns a non-zero count.

5. Validate the updated Caddyfile inside `<existing-caddy-container>` **before** reloading:
   ```bash
   docker exec <existing-caddy-container> caddy validate --config /etc/caddy/Caddyfile
   ```
   If validation fails, restore the backup immediately (writing in-place if single-file mounted) and stop.

6. Reload Caddy **without restarting** the container (zero-downtime reload for existing sites):
   ```bash
   docker exec <existing-caddy-container> caddy reload --config /etc/caddy/Caddyfile --force
   ```

> **Note on Clinic PWA & Service Worker behind HTTP Basic Auth:**  
> Standard browser tabs work behind Caddy `basic_auth` for the clinic UI and `/api/v1/*`. However, `<link rel="manifest">` omits credentials by default (returning HTTP `401` for `manifest.webmanifest`), and installed standalone PWAs / background service-worker updates (especially on mobile/WebKit) do not reliably persist Basic Auth. For installed-PWA or offline/service-worker trials, replace `basic_auth` on `<staging-clinic-domain>` with a VPN/IP allowlist or a cookie-based `forward_auth` gate.

---

## 6. Start Stack, Bootstrap Owner, Remove Token, and Verify

> **NEEDS OWNER APPROVAL** (starting containers and bootstrapping the initial synthetic owner).

1. Start the four staging services (project `caddy` will **not** start):
   ```bash
   cd <staging-dir>/deploy/strato-vps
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

## 7. Rollback (Leaving All Other Sites Untouched)

> **NEEDS OWNER APPROVAL** (stopping staging containers and restoring the previous Caddy configuration).

> **WARNING — DATA LOSS:**  
> **`docker compose ... down -v` permanently deletes the staging PostgreSQL volumes (`clinic-db-data`, `public-db-data`) and Data Protection keys (`clinic-dpkeys`).**  
> Use `down` (without `-v`) to stop containers while preserving staging databases. Only add `-v` if you explicitly intend to wipe all synthetic staging data.

1. Restore the backed-up Caddyfile in-place (preserving the bind-mounted inode), verify the staging domain is gone inside the container, validate, and reload `<existing-caddy-container>` without restarting:
   ```bash
   cat "<path-to-existing-Caddyfile>.bak.<timestamp>" > <path-to-existing-Caddyfile>
   docker exec <existing-caddy-container> grep -c '<staging-clinic-domain>' /etc/caddy/Caddyfile || true  # expect 0
   docker exec <existing-caddy-container> caddy validate --config /etc/caddy/Caddyfile
   docker exec <existing-caddy-container> caddy reload --config /etc/caddy/Caddyfile --force
   ```

2. Stop and remove only the Janaki staging containers (preserving staging volumes):
   ```bash
   cd <staging-dir>/deploy/strato-vps
   docker compose -f docker-compose.strato.yml -f docker-compose.shared-proxy.yml down
   ```
   *(If wiping all synthetic staging databases is explicitly approved, run `down -v` instead.)*

3. Optionally detach `<existing-caddy-container>` from both staging proxy networks and remove the empty networks (only if no other container uses them):
   ```bash
   docker network disconnect janaki-staging-public-proxy <existing-caddy-container>
   docker network disconnect janaki-staging-clinic-proxy <existing-caddy-container>
   docker network rm janaki-staging-public-proxy janaki-staging-clinic-proxy
   ```

4. Confirm all existing sites and containers still work:
   ```bash
   docker ps --format 'table {{.Names}}\t{{.Status}}'
   curl -fsSI "https://<existing-site-domain>/"
   free -m
   ```
