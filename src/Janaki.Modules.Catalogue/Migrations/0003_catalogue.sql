-- P03 Catalogue schema. Apply using the migration role only.
BEGIN;
CREATE TABLE IF NOT EXISTS catalogue.treatment (
    treatment_id UUID PRIMARY KEY,
    code TEXT NOT NULL UNIQUE CHECK (length(btrim(code)) > 0),
    name TEXT NOT NULL CHECK (length(btrim(name)) > 0),
    default_duration_minutes INTEGER NOT NULL CHECK (default_duration_minutes > 0),
    default_fee_npr NUMERIC(12,2) NOT NULL CHECK (default_fee_npr >= 0),
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    row_version BIGINT NOT NULL DEFAULT 1 CHECK (row_version > 0)
);
GRANT SELECT, INSERT, UPDATE ON catalogue.treatment TO janaki_clinic_app;
REVOKE DELETE, TRUNCATE ON catalogue.treatment FROM janaki_clinic_app;
COMMIT;
