#!/usr/bin/env bash
set -euo pipefail

CLINIC_IMG="${1:-janaki-clinic-api:ci}"
PUBLIC_IMG="${2:-janaki-public-web:ci}"

cleanup() {
  docker rm -f p01-smoke-clinic p01-smoke-public >/dev/null 2>&1 || true
}
trap cleanup EXIT
cleanup

echo "0. Verifying clinic API fails closed when ClinicDb is missing without explicit test override"
if docker run --rm "$CLINIC_IMG" >/dev/null 2>&1; then
  echo "ERROR: clinic API unexpectedly started without ConnectionStrings__ClinicDb"
  exit 1
fi

docker run -d --name p01-smoke-clinic -e JANAKI_ALLOW_INMEMORY_STORES=true -p 127.0.0.1:18080:8080 "$CLINIC_IMG" >/dev/null
docker run -d --name p01-smoke-public -p 127.0.0.1:18081:8081 "$PUBLIC_IMG" >/dev/null

for i in $(seq 1 30); do
  if curl -sf http://127.0.0.1:18080/health >/dev/null && curl -sf http://127.0.0.1:18081/health >/dev/null; then
    break
  fi
  sleep 1
done

echo "1. Clinic Blazor shell (/)"
curl -sf http://127.0.0.1:18080/ | grep -q "Janaki Dental Clinic"

echo "2. Blazor WASM framework asset (/_framework/blazor.webassembly.js)"
curl -sfI http://127.0.0.1:18080/_framework/blazor.webassembly.js | grep -q "200"

echo "3. PWA manifest (/manifest.webmanifest)"
curl -sf http://127.0.0.1:18080/manifest.webmanifest | grep -q "Janaki Dental Clinic"

echo "4. Service worker (/service-worker.js)"
curl -sfI http://127.0.0.1:18080/service-worker.js | grep -q "200"

echo "5. Clinic REST API (/api/v1/status) + mandatory no-store"
STATUS_HDRS=$(curl -sD - -o /tmp/status.json http://127.0.0.1:18080/api/v1/status)
echo "$STATUS_HDRS" | grep -iq "cache-control:.*no-store"
grep -q "Appointments" /tmp/status.json

echo "6. Unknown API (/api/v1/does-not-exist) returns 404 + no-store (not SPA HTML)"
NOTFOUND_CODE=$(curl -sD /tmp/nf.hdrs -o /dev/null -w "%{http_code}" http://127.0.0.1:18080/api/v1/does-not-exist)
[ "$NOTFOUND_CODE" = "404" ]
grep -iq "cache-control:.*no-store" /tmp/nf.hdrs

echo "7. Independent Public Website (/)"
PUBLIC_HOME=$(curl -sf http://127.0.0.1:18081/)
grep -Fq "Your smile deserves care." <<< "$PUBLIC_HOME"
grep -Fq "Synthetic preview only." <<< "$PUBLIC_HOME"
grep -Fq "not a photograph of Janaki Dental Clinic" <<< "$PUBLIC_HOME"
curl -sf -o /dev/null http://127.0.0.1:18081/images/janaki-consultation-concept.jpg

echo "8. Approved local brand assets (public and staff PWA)"
for asset in website-header.svg favicon.svg favicon-32.png; do
  curl -sf -o /dev/null "http://127.0.0.1:18081/images/brand/$asset"
done
curl -sf -o /dev/null http://127.0.0.1:18081/css/brand-tokens.css
for asset in website-header.svg app-icon-light-192.png app-icon-light-512.png app-icon-maskable-512.png; do
  curl -sf -o /dev/null "http://127.0.0.1:18080/images/brand/$asset"
done
curl -sf -o /dev/null http://127.0.0.1:18080/css/brand-shell.css
curl -sf -o /dev/null http://127.0.0.1:18080/css/brand-tokens.css
curl -sf http://127.0.0.1:18080/manifest.webmanifest | python3 -c '
import json, sys
manifest = json.load(sys.stdin)
assert manifest["theme_color"] == "#15574E"
assert {(i["src"], i["sizes"], i["purpose"]) for i in manifest["icons"]} == {
    ("images/brand/app-icon-light-192.png", "192x192", "any"),
    ("images/brand/app-icon-light-512.png", "512x512", "any"),
    ("images/brand/app-icon-maskable-512.png", "512x512", "maskable"),
}
'

echo "All P01 container smoke tests PASSED."
