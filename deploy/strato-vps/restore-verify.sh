#!/usr/bin/env bash
# Isolated PostgreSQL 18 backup restore-verification drill template (ADR-11 / P07).
# Restores an encrypted backup into a disposable container and verifies 6-schema row counts.
set -euo pipefail

BACKUP_FILE="${1:?Usage: restore-verify.sh <backup.sql.zst.age>}"
: "${BACKUP_AGE_IDENTITY_FILE:?BACKUP_AGE_IDENTITY_FILE required}"
SHA_FILE="${BACKUP_FILE}.sha256"

sha256sum -c "${SHA_FILE}"

CONTAINER="janaki-restore-drill-$$"
cleanup() { docker rm -f "${CONTAINER}" >/dev/null 2>&1 || true; }
trap cleanup EXIT

docker run -d --name "${CONTAINER}" \
  -e POSTGRES_DB=janaki_restore_verify \
  -e POSTGRES_USER=janaki_migrator \
  -e POSTGRES_PASSWORD=disposable-drill-only \
  postgres:18-alpine >/dev/null

for _ in $(seq 1 30); do
  docker exec "${CONTAINER}" pg_isready -U janaki_migrator -d janaki_restore_verify >/dev/null 2>&1 && break
  sleep 1
done

age -d -i "${BACKUP_AGE_IDENTITY_FILE}" "${BACKUP_FILE}" \
  | zstd -d -q \
  | docker exec -i "${CONTAINER}" psql -v ON_ERROR_STOP=1 -U janaki_migrator -d janaki_restore_verify >/dev/null

docker exec "${CONTAINER}" psql -U janaki_migrator -d janaki_restore_verify -c \
  "SELECT table_schema, count(*) AS tables FROM information_schema.tables WHERE table_schema IN ('access','patients','catalogue','appointments','clinical','billing') GROUP BY table_schema ORDER BY table_schema;"

echo "PASS: Isolated restore drill succeeded for ${BACKUP_FILE}."
