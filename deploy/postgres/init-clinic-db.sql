-- Idempotent P01 PostgreSQL 18 Clinic Database Foundation (synthetic dev/CI only; no production credentials)
-- Run with psql: :"DBNAME" is the connected database, so dev, staging and production names all work.
-- The role passwords below are dev/CI only; the STRATO stack replaces them (set-app-role-password.sh).
CREATE EXTENSION IF NOT EXISTS btree_gist;

CREATE SCHEMA IF NOT EXISTS patients;
CREATE SCHEMA IF NOT EXISTS appointments;
CREATE SCHEMA IF NOT EXISTS clinical;
CREATE SCHEMA IF NOT EXISTS billing;
CREATE SCHEMA IF NOT EXISTS catalogue;
CREATE SCHEMA IF NOT EXISTS access;

CREATE TABLE IF NOT EXISTS appointments.chair_reservation (
    reservation_id UUID PRIMARY KEY,
    chair_number INTEGER NOT NULL CHECK (chair_number > 0),
    start_utc TIMESTAMPTZ NOT NULL,
    end_utc TIMESTAMPTZ NOT NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    CONSTRAINT chk_chair_reservation_window CHECK (end_utc > start_utc),
    CONSTRAINT excl_chair_active_overlap
        EXCLUDE USING gist (
            chair_number WITH =,
            tstzrange(start_utc, end_utc, '[)') WITH &&
        )
        WHERE (is_active = TRUE)
);

REVOKE CONNECT ON DATABASE :"DBNAME" FROM PUBLIC;
REVOKE CREATE ON SCHEMA public FROM PUBLIC;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'janaki_clinic_app') THEN
        CREATE ROLE janaki_clinic_app LOGIN PASSWORD 'synthetic-dev-clinic-app';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'janaki_public_app') THEN
        CREATE ROLE janaki_public_app LOGIN PASSWORD 'synthetic-dev-public-app';
    END IF;
END $$;

GRANT CONNECT ON DATABASE :"DBNAME" TO janaki_clinic_app;
REVOKE CONNECT ON DATABASE :"DBNAME" FROM janaki_public_app;
GRANT USAGE ON SCHEMA patients, appointments, clinical, billing, catalogue, access TO janaki_clinic_app;
REVOKE CREATE ON SCHEMA patients, appointments, clinical, billing, catalogue, access FROM janaki_clinic_app;
GRANT SELECT, INSERT, UPDATE ON TABLE appointments.chair_reservation TO janaki_clinic_app;

-- P02 Access schema (idempotent; append-only access.activity & one-time bootstrap_state enforced via role revocation)
CREATE TABLE IF NOT EXISTS access.bootstrap_state (
    singleton_id SMALLINT PRIMARY KEY CHECK (singleton_id = 1),
    completed_utc TIMESTAMPTZ NOT NULL,
    owner_account_id UUID NOT NULL
);

CREATE TABLE IF NOT EXISTS access.staff_account (
    account_id UUID PRIMARY KEY,
    username TEXT NOT NULL UNIQUE,
    display_name TEXT NOT NULL,
    password_hash TEXT NOT NULL,
    security_stamp TEXT NOT NULL,
    totp_secret_protected TEXT NOT NULL,
    last_totp_step BIGINT NOT NULL DEFAULT -1,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    failed_login_count INTEGER NOT NULL DEFAULT 0,
    lockout_end_utc TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS access.staff_role (
    account_id UUID NOT NULL REFERENCES access.staff_account(account_id) ON DELETE CASCADE,
    role_name TEXT NOT NULL,
    PRIMARY KEY (account_id, role_name)
);

CREATE TABLE IF NOT EXISTS access.registered_device (
    device_id TEXT PRIMARY KEY,
    label TEXT NOT NULL,
    credential_hash TEXT NOT NULL,
    credential_version INTEGER NOT NULL DEFAULT 1,
    is_shared_workstation BOOLEAN NOT NULL DEFAULT TRUE,
    is_blocked BOOLEAN NOT NULL DEFAULT FALSE,
    last_contact_utc TIMESTAMPTZ NOT NULL
);

CREATE TABLE IF NOT EXISTS access.session (
    session_id UUID PRIMARY KEY,
    token_hash TEXT NOT NULL UNIQUE,
    account_id UUID NOT NULL REFERENCES access.staff_account(account_id),
    account_security_stamp TEXT NOT NULL,
    device_id TEXT NOT NULL REFERENCES access.registered_device(device_id),
    device_credential_version INTEGER NOT NULL DEFAULT 1,
    issued_utc TIMESTAMPTZ NOT NULL,
    last_seen_utc TIMESTAMPTZ NOT NULL,
    expires_utc TIMESTAMPTZ NOT NULL,
    revoked_utc TIMESTAMPTZ NULL,
    mfa_verified_utc TIMESTAMPTZ NOT NULL
);

CREATE TABLE IF NOT EXISTS access.recovery_code (
    code_id UUID PRIMARY KEY,
    account_id UUID NOT NULL REFERENCES access.staff_account(account_id) ON DELETE CASCADE,
    code_hash TEXT NOT NULL,
    used_utc TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS access.activity (
    activity_id UUID PRIMARY KEY,
    occurred_utc TIMESTAMPTZ NOT NULL,
    actor_account_id UUID NULL,
    transmitting_account_id UUID NULL,
    action TEXT NOT NULL,
    resource_type TEXT NOT NULL,
    resource_id TEXT NOT NULL,
    outcome TEXT NOT NULL
);

GRANT SELECT, INSERT ON TABLE access.bootstrap_state TO janaki_clinic_app;
REVOKE UPDATE, DELETE, TRUNCATE ON TABLE access.bootstrap_state FROM janaki_clinic_app;
GRANT SELECT, INSERT, UPDATE ON TABLE access.staff_account TO janaki_clinic_app;
GRANT SELECT, INSERT, DELETE ON TABLE access.staff_role TO janaki_clinic_app;
GRANT SELECT, INSERT, UPDATE ON TABLE access.registered_device TO janaki_clinic_app;
GRANT SELECT, INSERT, UPDATE ON TABLE access.session TO janaki_clinic_app;
GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE access.recovery_code TO janaki_clinic_app;
GRANT SELECT, INSERT ON TABLE access.activity TO janaki_clinic_app;
REVOKE UPDATE, DELETE, TRUNCATE ON TABLE access.activity FROM janaki_clinic_app;
