#!/usr/bin/env bash
# Starts the website-only setup behind a temporary Caddy and checks what a visitor gets. Synthetic domain, no server access.
set -euo pipefail

IMG="${1:-janaki-public-web:ci}"
CADDY_IMG="${2:-caddy:2.9-alpine}"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
WORK="$(mktemp -d)"
DOMAIN=janakidental.test
CADDY="janaki-website-caddy-$$"
export JANAKI_PUBLIC_IMAGE="${IMG}" PUBLIC_DOMAIN="${DOMAIN}" CLINIC_SITE_ALLOW_INDEXING=true
export WEBSITE_PROXY_NETWORK="janaki-website-verify-$$"

compose() { docker compose -f "${ROOT}/deploy/strato-vps/docker-compose.website.yml" -p "janaki-website-verify-$$" "$@"; }
fail() { echo "ERROR: $1" >&2; exit 1; }
finish() {
  local status=$?
  trap - EXIT
  [[ "${status}" -eq 0 ]] || { compose logs --tail 40; docker logs --tail 40 "${CADDY}"; } || true
  docker rm -f "${CADDY}" >/dev/null 2>&1 || true
  compose down -v >/dev/null 2>&1 || true
  docker network rm "${WEBSITE_PROXY_NETWORK}" >/dev/null 2>&1 || true
  rm -rf "${WORK}"
  exit "${status}"
}
trap finish EXIT

echo "1. Starting the website and a temporary Caddy..."
docker network create "${WEBSITE_PROXY_NETWORK}" >/dev/null
compose up -d --no-build --wait --wait-timeout 60
{ printf '{\n\tlocal_certs\n}\n'; sed "s/janakidental\.example/${DOMAIN}/g" "${ROOT}/deploy/strato-vps/Caddyfile.website.example"; } > "${WORK}/Caddyfile"
docker run -d --name "${CADDY}" --network "${WEBSITE_PROXY_NETWORK}" -p 127.0.0.1:38443:443 \
  -v "${WORK}/Caddyfile:/etc/caddy/Caddyfile:ro" "${CADDY_IMG}" >/dev/null
for _ in $(seq 1 30); do
  docker cp "${CADDY}:/data/caddy/pki/authorities/local/root.crt" "${WORK}/ca.crt" >/dev/null 2>&1 && break
  sleep 1
done
get() {
  curl -sS --retry 10 --retry-delay 1 --retry-all-errors --max-time 15 --cacert "${WORK}/ca.crt" \
    --noproxy "${DOMAIN},www.${DOMAIN}" --connect-to "::127.0.0.1:38443" "$@"
}

echo "2. Checking the pages, the www redirect and search engine access..."
for page in / /Treatments /Contact /Privacy; do
  get -f "https://${DOMAIN}${page}" > "${WORK}/page.html"
  grep -q 'href="tel:' "${WORK}/page.html" || fail "${page} has no phone link"
  ! grep -qiE 'synthetic|preview|fictional|pending|noindex' "${WORK}/page.html" || fail "${page} still contains preview text"
done
[[ "$(get -o /dev/null -w '%{http_code} %{redirect_url}' "https://www.${DOMAIN}/Contact")" == "301 https://${DOMAIN}/Contact" ]] || fail "www does not redirect"
[[ "$(get -f "https://${DOMAIN}/robots.txt")" == *"Sitemap: https://${DOMAIN}/sitemap.xml"* ]] || fail "robots.txt has no sitemap"

echo "3. Checking that unfinished pages and the clinic app are absent..."
for path in /Team /Request /api/v1/status /service-worker.js; do
  [[ "$(get -o /dev/null -w '%{http_code}' "https://${DOMAIN}${path}")" == "404" ]] || fail "${path} is reachable"
done
[[ "$(compose ps -q | wc -l)" -eq 1 ]] || fail "more than the website is running"
[[ "$(docker inspect -f '{{json .HostConfig.PortBindings}}' "$(compose ps -q website)")" =~ ^(\{\}|null)$ ]] || fail "the website publishes a host port"

echo "PASS: the public website works on its own over HTTPS."
