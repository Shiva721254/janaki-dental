#!/usr/bin/env bash
# Starts deploy/strato-vps/ exactly as the README describes, with random secrets and invented domains.
# Then creates the first owner and signs in over HTTPS. Uses a temporary copy. Host ports are 18081/18443,
# because 443 can already be taken on a shared CI machine; the real server file keeps 80/443.
set -euo pipefail

CLINIC_IMG="${1:-janaki-clinic-api:ci}"
PUBLIC_IMG="${2:-janaki-public-web:ci}"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
WORK="$(mktemp -d)"
STACK="${WORK}/deploy/strato-vps"
CLINIC_HOST=clinic.strato.test
export CURL_HOME="${WORK}"

compose() { docker compose -f "${STACK}/docker-compose.strato.yml" -p janaki-strato-verify "$@"; }

finish() {
  local status=$?
  trap - EXIT
  [[ "${status}" -eq 0 ]] || compose logs --tail 40 || true
  compose down -v >/dev/null 2>&1 || true
  rm -rf "${WORK}"
  exit "${status}"
}
trap finish EXIT

set_env() { sed -i "s|^$1=.*|$1=$2|" "${STACK}/.env"; }

echo "1. Preparing the staging template with random secrets..."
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
set_env PUBLIC_DOMAIN strato.test
set_env CLINIC_DOMAIN "${CLINIC_HOST}"
set_env ACME_EMAIL ci@strato.test
set_env JANAKI_CLINIC_IMAGE "${CLINIC_IMG}"
set_env JANAKI_PUBLIC_IMAGE "${PUBLIC_IMG}"
# Only difference from the real server: Caddy signs its own certificates instead of asking Let's Encrypt.
sed 's|^\temail .*|\tlocal_certs|' "${STACK}/Caddyfile.example" > "${STACK}/Caddyfile"

sed -i -e 's|"80:80"|"127.0.0.1:18081:80"|' -e 's|"443:443"|"127.0.0.1:18443:443"|' -e '/"443:443\/udp"/d' "${STACK}/docker-compose.strato.yml"
grep -q '127.0.0.1:18443:443' "${STACK}/docker-compose.strato.yml"

echo "2. Running the preflight check..."
bash "${STACK}/preflight-check.sh"

echo "3. Starting all five services..."
compose up -d --no-build --wait --wait-timeout 120

echo "4. Checking both sites over HTTPS with certificate verification..."
CA="${WORK}/caddy-root.crt"
for _ in $(seq 1 30); do
  compose cp caddy:/data/caddy/pki/authorities/local/root.crt "${CA}" >/dev/null 2>&1 && break
  sleep 1
done
cat > "${WORK}/.curlrc" <<EOF
cacert = "${CA}"
connect-to = "strato.test:443:127.0.0.1:18443"
connect-to = "${CLINIC_HOST}:443:127.0.0.1:18443"
noproxy = "strato.test,${CLINIC_HOST}"
max-time = 20
EOF
curl -fsS --retry 15 --retry-delay 1 --retry-all-errors -o /dev/null https://strato.test/health
curl -fsS --retry 15 --retry-delay 1 --retry-all-errors -o /dev/null "https://${CLINIC_HOST}/health"

echo "5. Creating the first owner with bootstrap-owner.sh..."
JANAKI_BOOTSTRAP_TOKEN="$(sed -n 's/^JANAKI_BOOTSTRAP_TOKEN=//p' "${STACK}/.env")"
export JANAKI_BOOTSTRAP_TOKEN
export CLINIC_BASE_URL="https://${CLINIC_HOST}" OWNER_USERNAME=ci.owner OWNER_DISPLAY_NAME="CI Owner"
OWNER_INITIAL_PASSWORD="Ci-$(openssl rand -hex 16)!A"
export OWNER_INITIAL_PASSWORD
bash "${STACK}/bootstrap-owner.sh" > "${WORK}/owner.json"

echo "6. Removing the bootstrap token and signing in with password and authenticator code..."
set_env JANAKI_BOOTSTRAP_TOKEN ""
unset JANAKI_BOOTSTRAP_TOKEN
compose up -d --no-build --wait clinic-api
curl -fsS --retry 15 --retry-delay 1 --retry-all-errors -o /dev/null "https://${CLINIC_HOST}/health"
python3 "${ROOT}/deploy/strato_login_payload.py" "${WORK}/owner.json" > "${WORK}/login.json"
CSRF="$(curl -fsS -c "${WORK}/jar" "${CLINIC_BASE_URL}/api/v1/auth/csrf" | python3 -c 'import json,sys; print(json.load(sys.stdin)["token"])')"
curl -fsS -b "${WORK}/jar" -c "${WORK}/jar" -o /dev/null -H "Content-Type: application/json" -H "X-CSRF-TOKEN: ${CSRF}" \
  --data-binary "@${WORK}/login.json" "${CLINIC_BASE_URL}/api/v1/auth/login"
curl -fsS -b "${WORK}/jar" "${CLINIC_BASE_URL}/api/v1/auth/me" | grep -q '"username":"ci.owner"'

echo "7. Checking that no synthetic dev password works..."
# -h <container address> makes PostgreSQL ask for the password; local connections are trusted by default.
can_connect() {
  compose exec -T -e "PGPASSWORD=$3" "$1-db" \
    sh -c "psql -h \"\$(hostname -i)\" -U $2 -d \"\$POSTGRES_DB\" -c 'SELECT 1'" >/dev/null 2>&1
}
for db in clinic public; do
  real="$(sed -n "s/^${db^^}_DB_APP_PASSWORD=//p" "${STACK}/.env")"
  can_connect "${db}" "janaki_${db}_app" "${real}" || { echo "ERROR: ${db} app role rejects its .env password" >&2; exit 1; }
  for role in clinic public; do
    if can_connect "${db}" "janaki_${role}_app" "synthetic-dev-${role}-app"; then
      echo "ERROR: janaki_${role}_app accepts its dev password on ${db}-db" >&2
      exit 1
    fi
  done
done

echo "8. Checking public-web cannot reach clinic-api (with positive control)..."
public_can_connect() {
  compose exec -T public-web timeout 2 bash -c "exec 3<>/dev/tcp/$1/$2" >/dev/null 2>&1
}
public_can_connect public-db 5432 || { echo "ERROR: positive control failed — public-web could not reach public-db:5432" >&2; exit 1; }
clinic_cid="$(compose ps -q clinic-api)"
clinic_ips="$(docker inspect --format '{{range .NetworkSettings.Networks}}{{.IPAddress}} {{end}}' "${clinic_cid}")"
test -n "${clinic_ips// /}" || { echo "ERROR: could not resolve clinic-api IP addresses" >&2; exit 1; }
for target in clinic-api janaki-staging-clinic ${clinic_ips}; do
  if public_can_connect "${target}" 8080; then
    echo "ERROR: public-web reached clinic-api via ${target}:8080" >&2
    exit 1
  fi
done

echo "PASS: the STRATO stack starts, creates an owner, isolates public-web from clinic-api and accepts a sign-in."
