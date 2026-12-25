-- Disposable public development database only. Execute explicitly as the separate migration role.
CREATE SCHEMA IF NOT EXISTS public_web;
CREATE TABLE IF NOT EXISTS public_web.synthetic_request (
    request_id uuid PRIMARY KEY,
    treatment text NOT NULL CHECK (treatment IN ('exam-demo', 'cleaning-demo')),
    preferred_date date NOT NULL CHECK (preferred_date BETWEEN DATE '2026-01-01' AND DATE '2099-12-31'),
    contact text NOT NULL CHECK (contact IN ('0000000000', '0000000001')),
    on_behalf text NOT NULL CHECK (on_behalf IN ('self', 'other')),
    received_utc timestamptz NOT NULL DEFAULT now()
);
REVOKE ALL ON public_web.synthetic_request FROM PUBLIC;
GRANT USAGE ON SCHEMA public_web TO janaki_public_app;
GRANT SELECT, INSERT ON public_web.synthetic_request TO janaki_public_app;
REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON public_web.synthetic_request FROM janaki_public_app;
