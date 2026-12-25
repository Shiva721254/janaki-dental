#!/usr/bin/env bash
set -euo pipefail

COMPOSE="docker compose -f deploy/docker-compose.yml -p p01-db-verify"
cleanup() {
  $COMPOSE down -v >/dev/null 2>&1 || true
}
trap cleanup EXIT
cleanup

echo "1. Starting clean PostgreSQL 18 Compose instances (clinic-db + public-db)..."
$COMPOSE up -d --wait clinic-db public-db

echo "2. Verifying all six approved clinic schemas exist..."
SCHEMAS=$($COMPOSE exec -T clinic-db psql -U janaki_migrator -d janaki_clinic_dev -tAc \
  "SELECT string_agg(schema_name, ',' ORDER BY schema_name) FROM information_schema.schemata WHERE schema_name IN ('patients','appointments','clinical','billing','catalogue','access');")
echo "   Found schemas: $SCHEMAS"
[ "$SCHEMAS" = "access,appointments,billing,catalogue,clinical,patients" ]

echo "3. Verifying restricted clinic runtime role cannot execute DDL..."
if $COMPOSE exec -T -e PGPASSWORD=synthetic-dev-clinic-app clinic-db \
  psql -U janaki_clinic_app -d janaki_clinic_dev -v ON_ERROR_STOP=1 -c "CREATE TABLE patients.forbidden_ddl (id INT);" >/dev/null 2>&1; then
  echo "ERROR: janaki_clinic_app was unexpectedly allowed to run DDL"
  exit 1
fi

echo "4. Verifying public runtime role is denied connection to clinic DB..."
if $COMPOSE exec -T -e PGPASSWORD=synthetic-dev-public-app clinic-db \
  psql -U janaki_public_app -d janaki_clinic_dev -c "SELECT 1;" >/dev/null 2>&1; then
  echo "ERROR: janaki_public_app unexpectedly connected to janaki_clinic_dev"
  exit 1
fi

echo "5. Verifying clinic runtime role is denied connection to public DB..."
if $COMPOSE exec -T -e PGPASSWORD=synthetic-dev-clinic-app public-db \
  psql -U janaki_clinic_app -d janaki_public_dev -c "SELECT 1;" >/dev/null 2>&1; then
  echo "ERROR: janaki_clinic_app unexpectedly connected to janaki_public_dev"
  exit 1
fi

echo "6. Verifying repeatable / idempotent initialization..."
$COMPOSE exec -T clinic-db psql -U janaki_migrator -d janaki_clinic_dev -v ON_ERROR_STOP=1 -f /docker-entrypoint-initdb.d/01-init-clinic-db.sql >/dev/null
$COMPOSE exec -T public-db psql -U janaki_public_migrator -d janaki_public_dev -v ON_ERROR_STOP=1 -f /docker-entrypoint-initdb.d/01-init-public-db.sql >/dev/null

echo "6a. Verifying repeatable P03 module-owned migrations..."
$COMPOSE exec -T clinic-db sh -eu -c '
  count=0
  for migration in /docker-entrypoint-initdb.d/*.sql; do
    case "$migration" in
      /docker-entrypoint-initdb.d/01-init-clinic-db.sql) continue ;;
    esac
    psql -U janaki_migrator -d janaki_clinic_dev -v ON_ERROR_STOP=1 -f "$migration" >/dev/null
    count=$((count + 1))
  done
  test "$count" -gt 0
'
P03_TABLES=$($COMPOSE exec -T clinic-db psql -U janaki_migrator -d janaki_clinic_dev -tAc \
  "SELECT count(*) FROM information_schema.tables WHERE (table_schema, table_name) IN (('patients','patient'), ('catalogue','treatment'), ('appointments','appointment'));")
[ "$P03_TABLES" = "3" ]
SYNC_TABLE=$($COMPOSE exec -T clinic-db psql -U janaki_migrator -d janaki_clinic_dev -tAc \
  "SELECT count(*) FROM information_schema.tables WHERE table_schema='access' AND table_name='sync_operation_log';")
[ "$SYNC_TABLE" = "1" ]
RECOVERY_TABLES=$($COMPOSE exec -T clinic-db psql -U janaki_migrator -d janaki_clinic_dev -tAc \
  "SELECT count(*) FROM information_schema.tables WHERE table_schema='access' AND table_name IN ('offline_recovery_challenge','offline_recovery_consumption','offline_recovery_enrollment_intent','offline_recovery_step_up','offline_recovery_candidate_reservation');")
[ "$RECOVERY_TABLES" = "5" ]

echo "7. Verifying append-only immutability on access.activity for janaki_clinic_app..."
if $COMPOSE exec -T -e PGPASSWORD=synthetic-dev-clinic-app clinic-db \
  psql -U janaki_clinic_app -d janaki_clinic_dev -v ON_ERROR_STOP=1 -c "DELETE FROM access.activity;" >/dev/null 2>&1; then
  echo "ERROR: janaki_clinic_app was unexpectedly allowed to DELETE from access.activity"
  exit 1
fi

echo "8. Verifying persistent Data Protection keys survive Docker container replacement..."
DP_VOL="p01-db-verify-dpkeys"
docker volume rm -f "$DP_VOL" >/dev/null 2>&1 || true
docker volume create "$DP_VOL" >/dev/null
docker rm -f p02-dp-c1 p02-dp-c2 >/dev/null 2>&1 || true
NET_NAME="p01-db-verify_clinic-net"
CONN_STR="Host=clinic-db;Database=janaki_clinic_dev;Username=janaki_clinic_app;Password=synthetic-dev-clinic-app"

docker run -d --name p02-dp-c1 --network "$NET_NAME" -p 127.0.0.1:18090:8080 \
  -v "$DP_VOL:/var/lib/janaki/dpkeys" \
  -e "ASPNETCORE_FORWARDEDHEADERS_ENABLED=true" \
  -e "ConnectionStrings__ClinicDb=$CONN_STR" \
  -e "JANAKI_DATA_PROTECTION_KEYS_DIR=/var/lib/janaki/dpkeys" \
  -e "JANAKI_BOOTSTRAP_TOKEN=ci-dp-bootstrap-2026" \
  janaki-clinic-api:ci >/dev/null

for i in $(seq 1 30); do curl -sf http://127.0.0.1:18090/health >/dev/null && break; sleep 1; done

BOOT_OUT=$(python3 - <<'PY'
import json, urllib.request
opener = urllib.request.build_opener()
r1 = opener.open(urllib.request.Request("http://127.0.0.1:18090/api/v1/auth/csrf", headers={"X-Forwarded-Proto": "https"}))
cookie = r1.headers.get("Set-Cookie").split(";")[0]
token = json.loads(r1.read())["token"]
payload = json.dumps({
    "bootstrapToken": "ci-dp-bootstrap-2026",
    "username": "dp.owner",
    "displayName": "DP Owner",
    "initialPassword": "StrongPass#2026!",
    "initialDeviceId": "dp-ws-01",
    "initialDeviceLabel": "DP Desk",
    "initialDeviceIsShared": True
}).encode()
req = urllib.request.Request("http://127.0.0.1:18090/api/v1/auth/bootstrap-owner", data=payload,
    headers={"Content-Type": "application/json", "X-CSRF-TOKEN": token, "Cookie": cookie, "X-Forwarded-Proto": "https"})
r2 = opener.open(req)
assert r2.status == 201
print(r2.read().decode())
PY
)

docker rm -f p02-dp-c1 >/dev/null
docker run -d --name p02-dp-c2 --network "$NET_NAME" -p 127.0.0.1:18090:8080 \
  -v "$DP_VOL:/var/lib/janaki/dpkeys" \
  -e "ASPNETCORE_FORWARDEDHEADERS_ENABLED=true" \
  -e "ConnectionStrings__ClinicDb=$CONN_STR" \
  -e "JANAKI_DATA_PROTECTION_KEYS_DIR=/var/lib/janaki/dpkeys" \
  janaki-clinic-api:ci >/dev/null

for i in $(seq 1 30); do curl -sf http://127.0.0.1:18090/health >/dev/null && break; sleep 1; done

BOOT_JSON="$BOOT_OUT" python3 - <<'PY'
import base64, hashlib, hmac, json, os, struct, time, urllib.request
data = json.loads(os.environ["BOOT_JSON"])
secret = data["owner"]["totpSecretBase32"]
dev_id = data["initialDevice"]["deviceId"]
dev_cred = data["initialDevice"]["deviceCredential"]
key = base64.b32decode(secret.upper() + "=" * ((8 - len(secret) % 8) % 8))
counter = int(time.time()) // 30
h = hmac.new(key, struct.pack(">Q", counter), hashlib.sha256).digest()
off = h[-1] & 0x0F
code = f"{(struct.unpack('>I', h[off:off+4])[0] & 0x7FFFFFFF) % 1000000:06d}"
r1 = urllib.request.urlopen(urllib.request.Request("http://127.0.0.1:18090/api/v1/auth/csrf", headers={"X-Forwarded-Proto": "https"}))
cookie = r1.headers.get("Set-Cookie").split(";")[0]
token = json.loads(r1.read())["token"]
payload = json.dumps({
    "username": "dp.owner",
    "password": "StrongPass#2026!",
    "mfaCode": code,
    "deviceId": dev_id,
    "deviceCredential": dev_cred
}).encode()
req = urllib.request.Request("http://127.0.0.1:18090/api/v1/auth/login", data=payload,
    headers={"Content-Type": "application/json", "X-CSRF-TOKEN": token, "Cookie": cookie, "X-Forwarded-Proto": "https"})
r2 = urllib.request.urlopen(req)
assert r2.status == 200
print("   Container replacement MFA login SUCCEEDED (HTTP 200).")
PY

docker rm -f p02-dp-c2 >/dev/null 2>&1 || true
docker volume rm -f "$DP_VOL" >/dev/null 2>&1 || true

echo "All Docker Compose PostgreSQL 18 foundation & P02-R02 access/key-persistence checks PASSED."
