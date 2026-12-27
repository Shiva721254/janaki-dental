-- P03 Patients schema. Apply using the migration role only.
BEGIN;
CREATE TABLE IF NOT EXISTS patients.patient (
    patient_id UUID PRIMARY KEY,
    clinic_number TEXT NOT NULL UNIQUE CHECK (length(btrim(clinic_number)) > 0),
    full_name TEXT NOT NULL CHECK (length(btrim(full_name)) > 0),
    phone TEXT NULL,
    date_of_birth DATE NULL,
    notes_non_clinical TEXT NOT NULL DEFAULT '',
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    row_version BIGINT NOT NULL DEFAULT 1 CHECK (row_version > 0),
    created_utc TIMESTAMPTZ NOT NULL,
    updated_utc TIMESTAMPTZ NOT NULL CHECK (updated_utc >= created_utc)
);
CREATE INDEX IF NOT EXISTS ix_patient_phone ON patients.patient (phone);
CREATE INDEX IF NOT EXISTS ix_patient_normalized_name ON patients.patient (lower(btrim(full_name)));
GRANT SELECT, INSERT, UPDATE ON patients.patient TO janaki_clinic_app;
REVOKE DELETE, TRUNCATE ON patients.patient FROM janaki_clinic_app;
COMMIT;
