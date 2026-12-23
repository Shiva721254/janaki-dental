-- Idempotent P01 PostgreSQL 18 Public Database Foundation (synthetic dev/CI only; no production credentials)
CREATE SCHEMA IF NOT EXISTS public_web;

REVOKE CONNECT ON DATABASE janaki_public_dev FROM PUBLIC;
REVOKE CREATE ON SCHEMA public FROM PUBLIC;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'janaki_public_app') THEN
        CREATE ROLE janaki_public_app LOGIN PASSWORD 'synthetic-dev-public-app';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'janaki_clinic_app') THEN
        CREATE ROLE janaki_clinic_app LOGIN PASSWORD 'synthetic-dev-clinic-app';
    END IF;
END $$;

GRANT CONNECT ON DATABASE janaki_public_dev TO janaki_public_app;
REVOKE CONNECT ON DATABASE janaki_public_dev FROM janaki_clinic_app;
GRANT USAGE ON SCHEMA public_web TO janaki_public_app;
REVOKE CREATE ON SCHEMA public_web FROM janaki_public_app;
