-- Idempotent P01 PostgreSQL 18 Clinic Database Foundation (synthetic dev/CI only; no production credentials)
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

REVOKE CONNECT ON DATABASE janaki_clinic_dev FROM PUBLIC;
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

GRANT CONNECT ON DATABASE janaki_clinic_dev TO janaki_clinic_app;
REVOKE CONNECT ON DATABASE janaki_clinic_dev FROM janaki_public_app;
GRANT USAGE ON SCHEMA patients, appointments, clinical, billing, catalogue, access TO janaki_clinic_app;
REVOKE CREATE ON SCHEMA patients, appointments, clinical, billing, catalogue, access FROM janaki_clinic_app;
GRANT SELECT, INSERT, UPDATE ON TABLE appointments.chair_reservation TO janaki_clinic_app;
