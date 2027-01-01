#!/usr/bin/env bash
# Encrypted PostgreSQL 18 nightly backup template for STRATO Linux VPS (ADR-11).
# Synthetic/template script only — requires explicit owner authorization, .env secrets,
# and an independent second European backup destination before production use.
set -euo pipefail

: "${CLINIC_DB_NAME:?CLINIC_DB_NAME required}"
: "${CLINIC_DB_MIGRATOR_USER:?CLINIC_DB_MIGRATOR_USER required}"
: "${BACKUP_AGE_PUBLIC_KEY:?BACKUP_AGE_PUBLIC_KEY required}"
BACKUP_DIR="${BACKUP_DIR:-/var/backups/janaki-clinic}"
COMPOSE_FILE="${COMPOSE_FILE:-docker-compose.strato.yml}"
STAMP="$(date -u +%Y%m%dT%H%M%SZ)"
OUT_FILE="${BACKUP_DIR}/clinic-${STAMP}.sql.zst.age"
SHA_FILE="${OUT_FILE}.sha256"

mkdir -p "${BACKUP_DIR}"
chmod 700 "${BACKUP_DIR}"

docker compose -f "${COMPOSE_FILE}" exec -T clinic-db \
  pg_dump -U "${CLINIC_DB_MIGRATOR_USER}" -d "${CLINIC_DB_NAME}" --format=plain --no-owner --no-privileges \
  | zstd -q -10 \
  | age -r "${BACKUP_AGE_PUBLIC_KEY}" -o "${OUT_FILE}"

sha256sum "${OUT_FILE}" > "${SHA_FILE}"
echo "Encrypted backup created: ${OUT_FILE} (verify checksum and copy to independent 2nd EU provider)."
