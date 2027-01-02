#!/usr/bin/env bash
# One-time initial Clinic Owner bootstrap helper for STRATO VPS deployments.
# Fetches CSRF token + cookie via GET /api/v1/auth/csrf and invokes POST /api/v1/auth/bootstrap-owner.
# All credentials must be supplied via environment variables; never hardcode secrets.
set -euo pipefail

: "${CLINIC_BASE_URL:?CLINIC_BASE_URL required (e.g. https://clinic.your-domain.tld)}"
: "${JANAKI_BOOTSTRAP_TOKEN:?JANAKI_BOOTSTRAP_TOKEN required}"
: "${OWNER_USERNAME:?OWNER_USERNAME required}"
: "${OWNER_DISPLAY_NAME:?OWNER_DISPLAY_NAME required}"
: "${OWNER_INITIAL_PASSWORD:?OWNER_INITIAL_PASSWORD required}"

export INITIAL_DEVICE_ID="${INITIAL_DEVICE_ID:-clinic-bootstrap-01}"
export INITIAL_DEVICE_LABEL="${INITIAL_DEVICE_LABEL:-Primary Clinic Workstation}"
export INITIAL_DEVICE_IS_SHARED="${INITIAL_DEVICE_IS_SHARED:-true}"

BASE_URL="${CLINIC_BASE_URL%/}"
COOKIE_JAR="$(mktemp)"
RESPONSE_BODY="$(mktemp)"
chmod 600 "${COOKIE_JAR}" "${RESPONSE_BODY}"
cleanup() { rm -f "${COOKIE_JAR}" "${RESPONSE_BODY}"; }
trap cleanup EXIT

CSRF_JSON="$(curl -fsS -c "${COOKIE_JAR}" "${BASE_URL}/api/v1/auth/csrf")"

if command -v jq >/dev/null 2>&1; then
  CSRF_TOKEN="$(printf '%s' "${CSRF_JSON}" | jq -er '.token')"
  PAYLOAD="$(jq -n \
    --arg bootstrapToken "${JANAKI_BOOTSTRAP_TOKEN}" \
    --arg username "${OWNER_USERNAME}" \
    --arg displayName "${OWNER_DISPLAY_NAME}" \
    --arg initialPassword "${OWNER_INITIAL_PASSWORD}" \
    --arg initialDeviceId "${INITIAL_DEVICE_ID}" \
    --arg initialDeviceLabel "${INITIAL_DEVICE_LABEL}" \
    --argjson initialDeviceIsShared "${INITIAL_DEVICE_IS_SHARED}" \
    '{bootstrapToken:$bootstrapToken,username:$username,displayName:$displayName,initialPassword:$initialPassword,initialDeviceId:$initialDeviceId,initialDeviceLabel:$initialDeviceLabel,initialDeviceIsShared:$initialDeviceIsShared}')"
elif command -v python3 >/dev/null 2>&1; then
  CSRF_TOKEN="$(printf '%s' "${CSRF_JSON}" | python3 -c 'import json,sys; print(json.load(sys.stdin)["token"])')"
  PAYLOAD="$(python3 -c 'import json,os; print(json.dumps({
    "bootstrapToken": os.environ["JANAKI_BOOTSTRAP_TOKEN"],
    "username": os.environ["OWNER_USERNAME"],
    "displayName": os.environ["OWNER_DISPLAY_NAME"],
    "initialPassword": os.environ["OWNER_INITIAL_PASSWORD"],
    "initialDeviceId": os.environ["INITIAL_DEVICE_ID"],
    "initialDeviceLabel": os.environ["INITIAL_DEVICE_LABEL"],
    "initialDeviceIsShared": os.environ["INITIAL_DEVICE_IS_SHARED"].lower() == "true"
  }))')"
else
  echo "FAIL: Either 'jq' or 'python3' is required to safely parse CSRF tokens and encode JSON." >&2
  exit 1
fi

HTTP_STATUS="$(curl -sS -o "${RESPONSE_BODY}" -w '%{http_code}' \
  -b "${COOKIE_JAR}" \
  -H "Content-Type: application/json" \
  -H "X-CSRF-TOKEN: ${CSRF_TOKEN}" \
  -X POST "${BASE_URL}/api/v1/auth/bootstrap-owner" \
  --data-binary "${PAYLOAD}")"

if [[ "${HTTP_STATUS}" != "201" ]]; then
  echo "FAIL: Bootstrap request returned HTTP ${HTTP_STATUS}." >&2
  cat "${RESPONSE_BODY}" >&2
  echo >&2
  exit 1
fi

cat "${RESPONSE_BODY}"
echo
echo "Bootstrap complete. Store the TOTP secret and recovery codes offline, then unset JANAKI_BOOTSTRAP_TOKEN."
