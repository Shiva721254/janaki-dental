#!/usr/bin/env bash
# Verifies STRATO shared-proxy mode in CI using a separate temporary Caddy container that plays
# the role of the existing host Caddy. Uses high loopback host ports (28081/28443) so it never
# clashes with port 80/443 on the CI runner, and verifies full cleanup on exit.
set -euo pipefail

CLINIC_IMG="${1:-janaki-clinic-api:ci}"
PUBLIC_IMG="${2:-janaki-public-web:ci}"
CADDY_IMG="${3:-caddy:2.9-alpine}"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
WORK="$(mktemp -d)"
STACK="${WORK}/deploy/strato-vps"
PUBLIC_HOST="strato-shared.test"
CLINIC_HOST="clinic.strato-shared.test"
PROJECT_NAME="janaki-strato-shared-verify"
SHARED_NET="janaki-shared-proxy-ci-$$"
TEMP_CADDY="janaki-ci-existing-caddy-$$"
CLEANED_UP=false

compose() {
  docker compose \
    -f "${STACK}/docker-compose.strato.yml" \
    -f "${STACK}/docker-compose.shared-proxy.yml" \
    -p "${PROJECT_NAME}" "$@"
}

cleanup_resources() {
  docker rm -f "${TEMP_CADDY}" >/dev/null 2>&1 || true
  compose down -v --remove-orphans >/dev/null 2>&1 || true
  docker network rm "${SHARED_NET}" >/dev/null 2>&1 || true
}

finish() {
  local status=$?
  trap - EXIT
  if [[ "${status}" -ne 0 ]]; then
    compose logs --tail 40 || true
    docker logs --tail 40 "${TEMP_CADDY}" 2>&1 || true
  fi
  if [[ "${CLEANED_UP}" != "true" ]]; then
    cleanup_resources
  fi
  rm -rf "${WORK}"
  exit "${status}"
}
trap finish EXIT

set_env() { sed -i "s|^$1=.*|$1=$2|" "${STACK}/.env"; }

echo "1. Preparing isolated shared-proxy workspace and external proxy network..."
mkdir -p "${WORK}/src"
cp -r "${ROOT}/deploy" "${WORK}/deploy"
for module in Patients Catalogue Appointments Access; do
  mkdir -p "${WORK}/src/Janaki.Modules.${module}"
  cp -r "${ROOT}/src/Janaki.Modules.${module}/Migrations" "${WORK}/src/Janaki.Modules.${module}/"
done
cp "${STACK}/staging-nonprofessionals.env.example" "${STACK}/.env"
for name in CLINIC_DB_MIGRATOR_PASSWORD CLINIC_DB_APP_PASSWORD PUBLIC_DB_MIGRATOR_PASSWORD PUBLIC_DB_APP_PASSWORD JANAKI_BOOTSTRAP_TOKEN; do
  set_env "${name}" "$(openssl rand -hex 32)"
done
set_env PUBLIC_DOMAIN "${PUBLIC_HOST}"
set_env JANAKI_CLINIC_IMAGE "${CLINIC_IMG}"
set_env JANAKI_PUBLIC_IMAGE "${PUBLIC_IMG}"
# Remove standalone Caddy settings and ensure no local Caddyfile exists in shared-proxy mode.
sed -i '/^CADDY_IMAGE=/d; /^ACME_EMAIL=/d; /^CLINIC_DOMAIN=/d' "${STACK}/.env"
rm -f "${STACK}/Caddyfile"

echo "2. Verifying preflight-check.sh --shared (negative and positive)..."
if bash "${STACK}/preflight-check.sh" --shared >/dev/null 2>&1; then
  echo "ERROR: preflight-check.sh --shared succeeded without SHARED_PROXY_NETWORK" >&2
  exit 1
fi
printf '\nSHARED_PROXY_NETWORK=%s\n' "${SHARED_NET}" >> "${STACK}/.env"
bash "${STACK}/preflight-check.sh" --shared

echo "3. Creating external proxy network and validating Compose config..."
docker network create "${SHARED_NET}" >/dev/null
compose config --quiet

echo "4. Starting the four Janaki services (no project Caddy)..."
compose up -d --no-build --wait --wait-timeout 120

RUNNING_COUNT="$(compose ps -q | wc -l | tr -d ' ')"
if [[ "${RUNNING_COUNT}" != "4" ]]; then
  echo "ERROR: expected exactly 4 Janaki containers in shared-proxy mode, found ${RUNNING_COUNT}" >&2
  compose ps >&2
  exit 1
fi

echo "5. Verifying zero published host ports and provisional memory limits..."
for svc in clinic-db public-db clinic-api public-web; do
  cid="$(compose ps -q "${svc}")"
  bindings="$(docker inspect --format '{{json .HostConfig.PortBindings}}' "${cid}")"
  if [[ "${bindings}" != "{}" && "${bindings}" != "null" ]]; then
    echo "ERROR: ${svc} publishes host ports: ${bindings}" >&2
    exit 1
  fi
  mem="$(docker inspect --format '{{.HostConfig.Memory}}' "${cid}")"
  if [[ "${mem}" -le 0 ]]; then
    echo "ERROR: ${svc} has no memory limit configured" >&2
    exit 1
  fi
done

echo "6. Starting separate temporary Caddy (simulating existing host Caddy)..."
REVIEWER_PASS="$(openssl rand -hex 24)"
REVIEWER_HASH="$(docker run --rm "${CADDY_IMG}" caddy hash-password --plaintext "${REVIEWER_PASS}")"
python3 - "${STACK}/Caddyfile.shared-proxy.example" "${WORK}/Caddyfile.shared" "${PUBLIC_HOST}" "${CLINIC_HOST}" "${REVIEWER_HASH}" <<'PY'
import sys
src, dst, pub, clinic, pw_hash = sys.argv[1:6]
text = open(src, "r", encoding="utf-8").read()
text = text.replace("staging-public.example.com", pub)
text = text.replace("staging-clinic.example.com", clinic)
text = text.replace("REPLACE_WITH_CADDY_BCRYPT_HASH", pw_hash)
open(dst, "w", encoding="utf-8").write("{\n\tlocal_certs\n}\n\n" + text)
PY

docker run -d \
  --name "${TEMP_CADDY}" \
  --network "${SHARED_NET}" \
  -p "127.0.0.1:28081:80" \
  -p "127.0.0.1:28443:443" \
  -v "${WORK}/Caddyfile.shared:/etc/caddy/Caddyfile:ro" \
  "${CADDY_IMG}" >/dev/null

CA="${WORK}/caddy-root.crt"
for _ in $(seq 1 30); do
  docker cp "${TEMP_CADDY}:/data/caddy/pki/authorities/local/root.crt" "${CA}" >/dev/null 2>&1 && break
  sleep 1
done
test -s "${CA}"

TLS_ARGS=(
  --silent --show-error --cacert "${CA}"
  --connect-to "${PUBLIC_HOST}:443:127.0.0.1:28443"
  --connect-to "${CLINIC_HOST}:443:127.0.0.1:28443"
  --noproxy "${PUBLIC_HOST},${CLINIC_HOST}"
  --max-time 20
)

echo "7. Checking both sites refuse unauthenticated access (HTTP 401)..."
for url in \
  "https://${PUBLIC_HOST}/health" \
  "https://${PUBLIC_HOST}/" \
  "https://${CLINIC_HOST}/health" \
  "https://${CLINIC_HOST}/" \
  "https://${CLINIC_HOST}/service-worker.js" \
  "https://${CLINIC_HOST}/manifest.webmanifest" \
  "https://${CLINIC_HOST}/api/v1/auth/csrf"; do
  code=""
  for _ in $(seq 1 15); do
    code="$(curl "${TLS_ARGS[@]}" -o /dev/null -w '%{http_code}' "${url}" || true)"
    [[ "${code}" == "401" ]] && break
    sleep 1
  done
  if [[ "${code}" != "401" ]]; then
    echo "ERROR: expected HTTP 401 without reviewer sign-in for ${url}, got ${code}" >&2
    exit 1
  fi
done

echo "8. Checking both sites, security headers, and clinic PWA assets over HTTPS with reviewer sign-in..."
cat > "${WORK}/.curlrc" <<EOF
cacert = "${CA}"
connect-to = "${PUBLIC_HOST}:443:127.0.0.1:28443"
connect-to = "${CLINIC_HOST}:443:127.0.0.1:28443"
noproxy = "${PUBLIC_HOST},${CLINIC_HOST}"
user = "reviewer:${REVIEWER_PASS}"
max-time = 20
EOF
chmod 600 "${WORK}/.curlrc"
export CURL_HOME="${WORK}"

check_headers() {
  local url="$1"
  local hdr="${WORK}/headers.txt"
  curl -fsS --retry 10 --retry-delay 1 --retry-all-errors -D "${hdr}" -o /dev/null "${url}"
  grep -qi '^strict-transport-security:' "${hdr}" || { echo "ERROR: missing HSTS on ${url}" >&2; exit 1; }
  grep -qi '^x-content-type-options:[[:space:]]*nosniff' "${hdr}" || { echo "ERROR: missing nosniff on ${url}" >&2; exit 1; }
  grep -qi '^referrer-policy:[[:space:]]*no-referrer' "${hdr}" || { echo "ERROR: missing Referrer-Policy on ${url}" >&2; exit 1; }
  if grep -qi '^server:' "${hdr}"; then
    echo "ERROR: Server header should be stripped on ${url}" >&2
    exit 1
  fi
}

check_headers "https://${PUBLIC_HOST}/health"
check_headers "https://${PUBLIC_HOST}/"
check_headers "https://${CLINIC_HOST}/health"
check_headers "https://${CLINIC_HOST}/"

for asset in /service-worker.js /service-worker-assets.js /_framework/blazor.webassembly.js /manifest.webmanifest; do
  curl -fsS -o /dev/null "https://${CLINIC_HOST}${asset}"
done

echo "9. Creating the first owner and signing in over HTTPS behind reviewer Basic Auth..."
JANAKI_BOOTSTRAP_TOKEN="$(sed -n 's/^JANAKI_BOOTSTRAP_TOKEN=//p' "${STACK}/.env")"
export JANAKI_BOOTSTRAP_TOKEN
export CLINIC_BASE_URL="https://${CLINIC_HOST}" OWNER_USERNAME=ci.owner OWNER_DISPLAY_NAME="CI Owner"
OWNER_INITIAL_PASSWORD="Ci-$(openssl rand -hex 16)!A"
export OWNER_INITIAL_PASSWORD
bash "${STACK}/bootstrap-owner.sh" > "${WORK}/owner.json"

set_env JANAKI_BOOTSTRAP_TOKEN ""
unset JANAKI_BOOTSTRAP_TOKEN
compose up -d --no-build --wait clinic-api
curl -fsS --retry 15 --retry-delay 1 --retry-all-errors -o /dev/null "https://${CLINIC_HOST}/health"

python3 "${ROOT}/deploy/strato_login_payload.py" "${WORK}/owner.json" > "${WORK}/login.json"
CSRF_HDR="${WORK}/csrf-headers.txt"
CSRF="$(curl -fsS -D "${CSRF_HDR}" -c "${WORK}/jar" "${CLINIC_BASE_URL}/api/v1/auth/csrf" | python3 -c 'import json,sys; print(json.load(sys.stdin)["token"])')"
grep -qi '^cache-control:.*no-store' "${CSRF_HDR}" || { echo "ERROR: missing Cache-Control: no-store on /api/*" >&2; exit 1; }
grep -qi '^pragma:[[:space:]]*no-cache' "${CSRF_HDR}" || { echo "ERROR: missing Pragma: no-cache on /api/*" >&2; exit 1; }
curl -fsS -b "${WORK}/jar" -c "${WORK}/jar" -o /dev/null \
  -H "Content-Type: application/json" \
  -H "X-CSRF-TOKEN: ${CSRF}" \
  --data-binary "@${WORK}/login.json" \
  "${CLINIC_BASE_URL}/api/v1/auth/login"
curl -fsS -b "${WORK}/jar" "${CLINIC_BASE_URL}/api/v1/auth/me" | grep -q '"username":"ci.owner"'

echo "10. Verifying the temporary Caddy cannot reach either database..."
for db in clinic-db public-db; do
  db_cid="$(compose ps -q "${db}")"
  nets="$(docker inspect --format '{{range $k, $v := .NetworkSettings.Networks}}{{$k}} {{end}}' "${db_cid}")"
  if [[ " ${nets} " == *" ${SHARED_NET} "* ]]; then
    echo "ERROR: ${db} is attached to external network ${SHARED_NET}" >&2
    exit 1
  fi
  db_ip="$(docker inspect --format '{{range .NetworkSettings.Networks}}{{.IPAddress}}{{end}}' "${db_cid}")"
  if docker exec "${TEMP_CADDY}" sh -c "nc -z -w 2 ${db} 5432" >/dev/null 2>&1; then
    echo "ERROR: temporary Caddy reached ${db}:5432 by hostname" >&2
    exit 1
  fi
  if [[ -n "${db_ip}" ]] && docker exec "${TEMP_CADDY}" sh -c "nc -z -w 2 ${db_ip} 5432" >/dev/null 2>&1; then
    echo "ERROR: temporary Caddy reached ${db} (${db_ip}:5432) by IP" >&2
    exit 1
  fi
done

echo "11. Verifying cleanup removes everything the test created..."
cleanup_resources
CLEANED_UP=true

if [[ -n "$(docker ps -a --filter "name=^${TEMP_CADDY}$" -q)" ]]; then
  echo "ERROR: temporary Caddy container still exists after cleanup" >&2
  exit 1
fi
if [[ -n "$(compose ps -aq 2>/dev/null || true)" ]]; then
  echo "ERROR: Janaki Compose containers still exist after cleanup" >&2
  exit 1
fi
if [[ -n "$(docker network ls --filter "name=^${SHARED_NET}$" -q)" ]]; then
  echo "ERROR: external network ${SHARED_NET} still exists after cleanup" >&2
  exit 1
fi

echo "PASS: STRATO shared-proxy mode verified (HTTPS, Basic Auth, owner bootstrap/sign-in, zero host ports, DB isolation, full cleanup)."
