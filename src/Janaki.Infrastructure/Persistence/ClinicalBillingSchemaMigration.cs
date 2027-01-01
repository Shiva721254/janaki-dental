namespace Janaki.Infrastructure.Persistence;

public static class ClinicalBillingSchemaMigration
{
    public const string MigrationId = "0004_clinical_and_billing_persistence";

    public const string Sql = """
        CREATE SCHEMA IF NOT EXISTS clinical;
        CREATE SCHEMA IF NOT EXISTS billing;

        CREATE TABLE IF NOT EXISTS clinical.medical_history (
            entry_id UUID PRIMARY KEY,
            patient_id UUID NOT NULL,
            category TEXT NOT NULL,
            status TEXT NOT NULL,
            summary TEXT NOT NULL,
            source TEXT NOT NULL,
            observed_date DATE NULL,
            reason_if_unknown TEXT NULL,
            reconciles_entry_id UUID NULL,
            recorded_by_account_id UUID NOT NULL,
            recorded_utc TIMESTAMPTZ NOT NULL
        );

        CREATE INDEX IF NOT EXISTS ix_clinical_medical_history_patient
            ON clinical.medical_history(patient_id, recorded_utc);

        CREATE TABLE IF NOT EXISTS clinical.dental_chart (
            entry_id UUID PRIMARY KEY,
            patient_id UUID NOT NULL,
            fdi_tooth_number INT NOT NULL,
            is_primary_tooth BOOLEAN NOT NULL,
            surface TEXT NOT NULL,
            finding_kind TEXT NOT NULL,
            finding_label TEXT NOT NULL,
            notes TEXT NOT NULL,
            corrects_entry_id UUID NULL,
            correction_reason TEXT NULL,
            recorded_by_account_id UUID NOT NULL,
            recorded_utc TIMESTAMPTZ NOT NULL
        );

        CREATE INDEX IF NOT EXISTS ix_clinical_dental_chart_patient
            ON clinical.dental_chart(patient_id, recorded_utc);

        CREATE TABLE IF NOT EXISTS clinical.clinical_visit (
            visit_id UUID PRIMARY KEY,
            patient_id UUID NOT NULL,
            appointment_id UUID NULL,
            status TEXT NOT NULL,
            diagnosis TEXT NOT NULL,
            treatment_summary TEXT NOT NULL,
            clinical_notes TEXT NOT NULL,
            paper_provenance TEXT NULL,
            paper_recorded_date DATE NULL,
            amends_visit_id UUID NULL,
            amendment_reason TEXT NULL,
            author_account_id UUID NOT NULL,
            created_utc TIMESTAMPTZ NOT NULL,
            finalized_utc TIMESTAMPTZ NULL,
            row_version BIGINT NOT NULL DEFAULT 1
        );

        CREATE INDEX IF NOT EXISTS ix_clinical_visit_patient
            ON clinical.clinical_visit(patient_id, created_utc);

        CREATE TABLE IF NOT EXISTS clinical.treatment_plan (
            plan_id UUID PRIMARY KEY,
            patient_id UUID NOT NULL,
            title TEXT NOT NULL,
            steps_json JSONB NOT NULL,
            created_by_account_id UUID NOT NULL,
            created_utc TIMESTAMPTZ NOT NULL,
            row_version BIGINT NOT NULL DEFAULT 1
        );

        CREATE INDEX IF NOT EXISTS ix_clinical_treatment_plan_patient
            ON clinical.treatment_plan(patient_id, created_utc);

        CREATE TABLE IF NOT EXISTS clinical.clinical_image (
            image_id UUID PRIMARY KEY,
            patient_id UUID NOT NULL,
            visit_id UUID NULL,
            modality TEXT NOT NULL,
            content_type TEXT NOT NULL,
            byte_length BIGINT NOT NULL,
            sha256_hex TEXT NOT NULL,
            is_for_presentation BOOLEAN NOT NULL,
            synthetic_storage_key TEXT NOT NULL,
            link_correction_reason TEXT NULL,
            uploaded_by_account_id UUID NOT NULL,
            uploaded_utc TIMESTAMPTZ NOT NULL
        );

        CREATE INDEX IF NOT EXISTS ix_clinical_image_patient
            ON clinical.clinical_image(patient_id, uploaded_utc);

        CREATE TABLE IF NOT EXISTS billing.invoice (
            invoice_id UUID PRIMARY KEY,
            patient_id UUID NOT NULL,
            visit_id UUID NULL,
            serial_number TEXT NULL,
            status TEXT NOT NULL,
            lines_json JSONB NOT NULL,
            subtotal_npr NUMERIC(12,2) NOT NULL,
            discount_total_npr NUMERIC(12,2) NOT NULL,
            net_total_npr NUMERIC(12,2) NOT NULL,
            notes TEXT NULL,
            created_by_account_id UUID NOT NULL,
            created_utc TIMESTAMPTZ NOT NULL,
            issued_utc TIMESTAMPTZ NULL,
            row_version BIGINT NOT NULL DEFAULT 1
        );

        CREATE UNIQUE INDEX IF NOT EXISTS ux_billing_invoice_serial_number
            ON billing.invoice(serial_number)
            WHERE serial_number IS NOT NULL;

        CREATE INDEX IF NOT EXISTS ix_billing_invoice_patient
            ON billing.invoice(patient_id, created_utc);

        CREATE INDEX IF NOT EXISTS ix_billing_invoice_effective_utc
            ON billing.invoice(COALESCE(issued_utc, created_utc));

        CREATE TABLE IF NOT EXISTS billing.invoice_serial_counter (
            clinic_date DATE PRIMARY KEY,
            last_seq INT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS billing.payment (
            payment_id UUID PRIMARY KEY,
            operation_id UUID NOT NULL UNIQUE,
            payload_hash TEXT NOT NULL,
            invoice_id UUID NOT NULL REFERENCES billing.invoice(invoice_id),
            patient_id UUID NOT NULL,
            method TEXT NOT NULL,
            amount_npr NUMERIC(12,2) NOT NULL CHECK (amount_npr > 0),
            status TEXT NOT NULL,
            is_overpayment_hold BOOLEAN NOT NULL,
            reference TEXT NULL,
            destination_label TEXT NULL,
            evidence_note TEXT NULL,
            recorded_by_account_id UUID NOT NULL,
            recorded_utc TIMESTAMPTZ NOT NULL,
            reconciled_by_account_id UUID NULL,
            reconciled_utc TIMESTAMPTZ NULL
        );

        CREATE INDEX IF NOT EXISTS ix_billing_payment_invoice
            ON billing.payment(invoice_id, recorded_utc);

        CREATE TABLE IF NOT EXISTS billing.billing_adjustment (
            adjustment_id UUID PRIMARY KEY,
            invoice_id UUID NOT NULL REFERENCES billing.invoice(invoice_id),
            target_payment_id UUID NULL,
            adjustment_type TEXT NOT NULL,
            amount_npr NUMERIC(12,2) NOT NULL CHECK (amount_npr >= 0),
            reason TEXT NOT NULL,
            status TEXT NOT NULL,
            requested_by_account_id UUID NOT NULL,
            requested_utc TIMESTAMPTZ NOT NULL,
            decided_by_account_id UUID NULL,
            decided_utc TIMESTAMPTZ NULL,
            decision_note TEXT NULL
        );

        CREATE INDEX IF NOT EXISTS ix_billing_adjustment_invoice
            ON billing.billing_adjustment(invoice_id, requested_utc);

        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'janaki_clinic_app') THEN
                GRANT USAGE ON SCHEMA clinical, billing TO janaki_clinic_app;
                REVOKE CREATE ON SCHEMA clinical, billing FROM janaki_clinic_app;
                GRANT SELECT, INSERT, UPDATE ON TABLE
                    clinical.medical_history,
                    clinical.dental_chart,
                    clinical.clinical_visit,
                    clinical.treatment_plan,
                    clinical.clinical_image,
                    billing.invoice,
                    billing.invoice_serial_counter,
                    billing.payment,
                    billing.billing_adjustment
                TO janaki_clinic_app;
                REVOKE DELETE, TRUNCATE ON TABLE
                    clinical.medical_history,
                    clinical.dental_chart,
                    clinical.clinical_visit,
                    clinical.treatment_plan,
                    clinical.clinical_image,
                    billing.invoice,
                    billing.invoice_serial_counter,
                    billing.payment,
                    billing.billing_adjustment
                FROM janaki_clinic_app;
            END IF;
        END $$;
        """;
}
