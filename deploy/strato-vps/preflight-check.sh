#!/usr/bin/env bash
# Fail-closed pre-launch validation for STRATO Linux VPS deployment (ADR-04 / ADR-11).
# Validates .env completeness, rejects placeholder/dev secrets, verifies Caddyfile (standalone mode)
# or SHARED_PROXY_NETWORK (shared-proxy mode), and checks SQL init scripts.
# Usage:
#   ./preflight-check.sh [path/to/.env]
#   ./preflight-check.sh --shared [path/to/.env]
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SHARED_MODE=false
ENV_FILE=""
for arg in "$@"; do
  case "${arg}" in
    --shared)
      SHARED_MODE=true
      ;;
    -*)
      echo "FAIL: Unknown option '${arg}' (supported: --shared)" >&2
      exit 1
      ;;
    *)
      if [[ -n "${ENV_FILE}" ]]; then
        echo "FAIL: Unexpected extra argument '${arg}'" >&2
        exit 1
      fi
      ENV_FILE="${arg}"
      ;;
  esac
done
ENV_FILE="${ENV_FILE:-${SCRIPT_DIR}/.env}"
CADDY_FILE="${SCRIPT_DIR}/Caddyfile"
FAILURES=0

fail() {
  echo "FAIL: $1" >&2
  FAILURES=$((FAILURES + 1))
}

check_file() {
  local path="$1"
  local label="$2"
  if [[ ! -f "${path}" ]]; then
    fail "Missing required file: ${label} (${path})"
  fi
}

if [[ ! -f "${ENV_FILE}" ]]; then
  fail "Environment file not found: ${ENV_FILE} (copy .env.example -> .env and populate real values)"
else
  # Parse KEY=VALUE lines safely without executing arbitrary shell code
  declare -A ENV_MAP=()
  while IFS= read -r raw_line || [[ -n "${raw_line}" ]]; do
    line="${raw_line%$'\r'}"
    [[ -z "${line}" || "${line}" =~ ^[[:space:]]*# ]] && continue
    if [[ "${line}" =~ ^([A-Za-z_][A-Za-z0-9_]*)=(.*)$ ]]; then
      key="${BASH_REMATCH[1]}"
      val="${BASH_REMATCH[2]}"
      val="${val%\"}"
      val="${val#\"}"
      val="${val%\'}"
      val="${val#\'}"
      ENV_MAP["${key}"]="${val}"
    fi
  done < "${ENV_FILE}"

  REQUIRED_VARS=(
    PUBLIC_DOMAIN
    JANAKI_CLINIC_IMAGE
    JANAKI_PUBLIC_IMAGE
    POSTGRES_IMAGE
    ASPNETCORE_ENVIRONMENT
    CLINIC_DB_NAME
    CLINIC_DB_MIGRATOR_USER
    CLINIC_DB_MIGRATOR_PASSWORD
    CLINIC_DB_APP_USER
    CLINIC_DB_APP_PASSWORD
    PUBLIC_DB_NAME
    PUBLIC_DB_MIGRATOR_USER
    PUBLIC_DB_MIGRATOR_PASSWORD
    PUBLIC_DB_APP_USER
    PUBLIC_DB_APP_PASSWORD
  )

  if [[ "${SHARED_MODE}" == "true" ]]; then
    REQUIRED_VARS+=(SHARED_PROXY_PUBLIC_NETWORK SHARED_PROXY_CLINIC_NETWORK)
  else
    REQUIRED_VARS+=(CLINIC_DOMAIN ACME_EMAIL CADDY_IMAGE)
  fi

  PLACEHOLDER_REGEX='(CHANGE_ME|REPLACE_WITH|placeholder|example\.com|synthetic-dev-|disposable-drill|changeme|password123|secret123|TODO)'

  for var in "${REQUIRED_VARS[@]}"; do
    val="${ENV_MAP[${var}]:-}"
    if [[ -z "${val}" ]]; then
      fail "Required variable '${var}' is missing or empty in ${ENV_FILE}"
      continue
    fi
    if [[ "${val}" =~ ${PLACEHOLDER_REGEX} ]] || [[ "${val,,}" =~ (change_me|replace_with|placeholder|synthetic-dev|disposable-drill) ]]; then
      fail "Variable '${var}' contains a placeholder or dev value"
    fi
  done

  # The SQL scripts grant permissions to these exact roles
  [[ "${ENV_MAP[CLINIC_DB_APP_USER]:-}" == "janaki_clinic_app" ]] || fail "CLINIC_DB_APP_USER must be janaki_clinic_app"
  [[ "${ENV_MAP[PUBLIC_DB_APP_USER]:-}" == "janaki_public_app" ]] || fail "PUBLIC_DB_APP_USER must be janaki_public_app"

  # Optional: present only until the first owner has been created
  if [[ "${ENV_MAP[JANAKI_BOOTSTRAP_TOKEN]:-}" =~ ${PLACEHOLDER_REGEX} ]]; then
    fail "Variable 'JANAKI_BOOTSTRAP_TOKEN' contains a placeholder value"
  fi

  PASSWORD_VARS=(
    CLINIC_DB_MIGRATOR_PASSWORD
    CLINIC_DB_APP_PASSWORD
    PUBLIC_DB_MIGRATOR_PASSWORD
    PUBLIC_DB_APP_PASSWORD
  )

  for pvar in "${PASSWORD_VARS[@]}"; do
    pval="${ENV_MAP[${pvar}]:-}"
    if [[ -n "${pval}" && "${#pval}" -lt 16 ]]; then
      fail "Password variable '${pvar}' must be at least 16 characters"
    fi
    if [[ "${pval}" =~ [^A-Za-z0-9_-] ]]; then
      fail "Password variable '${pvar}' may contain only letters, digits, '-' and '_' (try: openssl rand -hex 32)"
    fi
  done

  if [[ "${SHARED_MODE}" == "true" && -n "${ENV_MAP[SHARED_PROXY_PUBLIC_NETWORK]:-}" && "${ENV_MAP[SHARED_PROXY_PUBLIC_NETWORK]}" == "${ENV_MAP[SHARED_PROXY_CLINIC_NETWORK]:-}" ]]; then
    fail "SHARED_PROXY_PUBLIC_NETWORK and SHARED_PROXY_CLINIC_NETWORK must be distinct (public website must not share a network with clinic-api)"
  fi

  if [[ -n "${ENV_MAP[CLINIC_DB_APP_PASSWORD]:-}" && "${ENV_MAP[CLINIC_DB_APP_PASSWORD]}" == "${ENV_MAP[PUBLIC_DB_APP_PASSWORD]:-}" ]]; then
    fail "CLINIC_DB_APP_PASSWORD and PUBLIC_DB_APP_PASSWORD must be distinct (ADR-04 isolation)"
  fi

  if [[ -n "${ENV_MAP[CLINIC_DB_MIGRATOR_PASSWORD]:-}" && "${ENV_MAP[CLINIC_DB_MIGRATOR_PASSWORD]}" == "${ENV_MAP[CLINIC_DB_APP_PASSWORD]:-}" ]]; then
    fail "CLINIC_DB_MIGRATOR_PASSWORD and CLINIC_DB_APP_PASSWORD must be distinct"
  fi
fi

if [[ "${SHARED_MODE}" == "true" ]]; then
  check_file "${SCRIPT_DIR}/docker-compose.shared-proxy.yml" "docker-compose.shared-proxy.yml"
else
  check_file "${CADDY_FILE}" "Caddyfile"
  if [[ -f "${CADDY_FILE}" ]] && grep -qi 'example\.com' "${CADDY_FILE}"; then
    fail "Caddyfile still references placeholder domain 'example.com'"
  fi
fi

SQL_INIT_FILES=(
  "../postgres/init-clinic-db.sql"
  "../postgres/init-public-db.sql"
  "../../src/Janaki.Modules.Patients/Migrations/0003_patients.sql"
  "../../src/Janaki.Modules.Catalogue/Migrations/0003_catalogue.sql"
  "../../src/Janaki.Modules.Appointments/Migrations/0003_appointments.sql"
  "../../src/Janaki.Modules.Access/Migrations/0003_sync_operation_log.sql"
  "../postgres/04-clinical-and-billing.sql"
  "../postgres/05-public-request-inbox.sql"
  "../postgres/06-recall-reminders.sql"
  "set-app-role-password.sh"
)

for rel in "${SQL_INIT_FILES[@]}"; do
  check_file "${SCRIPT_DIR}/${rel}" "${rel}"
done

if [[ "${FAILURES}" -gt 0 ]]; then
  echo "PREFLIGHT FAILED: ${FAILURES} issue(s) found. Resolve all errors before deploying." >&2
  exit 1
fi

if [[ "${SHARED_MODE}" == "true" ]]; then
  echo "PASS: STRATO VPS shared-proxy preflight checks succeeded."
else
  echo "PASS: STRATO VPS preflight checks succeeded."
fi
