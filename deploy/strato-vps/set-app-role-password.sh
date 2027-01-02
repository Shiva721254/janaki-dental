#!/usr/bin/env bash
# Runs once, when PostgreSQL initialises an empty volume, after the SQL files.
# Gives the application role the password from .env and disables the other database's role,
# so that no synthetic dev password from deploy/postgres/ stays valid.
set -euo pipefail

: "${APP_ROLE:?APP_ROLE required}"
: "${APP_ROLE_PASSWORD:?APP_ROLE_PASSWORD required}"
: "${FOREIGN_ROLE:?FOREIGN_ROLE required}"
if [[ "${APP_ROLE}" == "${FOREIGN_ROLE}" ]]; then
  echo "FAIL: the clinic and public databases must use different application roles (ADR-04)" >&2
  exit 1
fi

# \getenv keeps the password out of the process list.
psql -v ON_ERROR_STOP=1 -U "${POSTGRES_USER}" -d "${POSTGRES_DB}" <<'SQL'
\getenv app_role APP_ROLE
\getenv app_role_password APP_ROLE_PASSWORD
\getenv foreign_role FOREIGN_ROLE
ALTER ROLE :"app_role" WITH PASSWORD :'app_role_password';
ALTER ROLE :"foreign_role" WITH NOLOGIN PASSWORD NULL;
SQL
