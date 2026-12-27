-- P03 Access-owned append-only synchronization log. Migration role only.
BEGIN;
CREATE TABLE IF NOT EXISTS access.sync_operation_log (
    operation_id UUID PRIMARY KEY CHECK (operation_id <> '00000000-0000-0000-0000-000000000000'),
    actor_account_id UUID NOT NULL CHECK (actor_account_id <> '00000000-0000-0000-0000-000000000000'),
    device_id TEXT NOT NULL CHECK (length(btrim(device_id)) > 0),
    payload_hash BYTEA NOT NULL CHECK (octet_length(payload_hash) = 32),
    sync_receipt_id UUID NOT NULL UNIQUE CHECK (sync_receipt_id <> '00000000-0000-0000-0000-000000000000'),
    receipt_payload TEXT NOT NULL CHECK (receipt_payload ~ '^[A-Za-z0-9_-]+$'),
    receipt_signature TEXT NOT NULL CHECK (receipt_signature ~ '^[A-Za-z0-9_-]{86}$')
);
GRANT SELECT, INSERT ON TABLE access.sync_operation_log TO janaki_clinic_app;
REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON TABLE access.sync_operation_log FROM janaki_clinic_app;
COMMIT;
