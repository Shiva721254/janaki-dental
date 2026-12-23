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

echo "7. Verifying append-only immutability on access.activity for janaki_clinic_app..."
if $COMPOSE exec -T -e PGPASSWORD=synthetic-dev-clinic-app clinic-db \
  psql -U janaki_clinic_app -d janaki_clinic_dev -v ON_ERROR_STOP=1 -c "DELETE FROM access.activity;" >/dev/null 2>&1; then
  echo "ERROR: janaki_clinic_app was unexpectedly allowed to DELETE from access.activity"
  exit 1
fi

echo "All Docker Compose PostgreSQL 18 foundation & P02 access checks PASSED."
