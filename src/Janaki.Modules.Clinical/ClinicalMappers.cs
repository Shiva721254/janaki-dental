using Janaki.Contracts;

namespace Janaki.Modules.Clinical;

internal static class ClinicalMappers
{
    public static MedicalHistoryEntryDto ToDto(MedicalHistoryEntryRecord r) => new(
        r.EntryId, r.PatientId, r.Category, r.Status, r.Summary, r.Source,
        r.ObservedDate, r.ReasonIfUnknown, r.ReconcilesEntryId,
        r.RecordedByAccountId, r.RecordedUtc);

    public static DentalChartEntryDto ToDto(DentalChartEntryRecord r) => new(
        r.EntryId, r.PatientId, r.FdiToothNumber, r.IsPrimaryTooth, r.Surface,
        r.FindingKind, r.FindingLabel, r.Notes, r.CorrectsEntryId,
        r.CorrectionReason, r.RecordedByAccountId, r.RecordedUtc);

    public static ClinicalVisitDto ToDto(ClinicalVisitRecord r) => new(
        r.VisitId, r.PatientId, r.AppointmentId, r.Status, r.Diagnosis,
        r.TreatmentSummary, r.ClinicalNotes, r.PaperProvenance, r.PaperRecordedDate,
        r.AmendsVisitId, r.AmendmentReason, r.AuthorAccountId,
        r.CreatedUtc, r.FinalizedUtc, r.RowVersion);

    public static TreatmentPlanDto ToDto(TreatmentPlanRecord r)
    {
        var completed = r.Steps.Count(s => s.Status == TreatmentPlanStepStatus.Completed);
        var totalNpr = r.Steps
            .Where(s => s.Status != TreatmentPlanStepStatus.Cancelled)
            .Sum(s => s.EstimatedFeeNpr);
        return new(r.PlanId, r.PatientId, r.Title, r.Steps,
            completed, r.Steps.Count, totalNpr,
            r.CreatedByAccountId, r.CreatedUtc, r.RowVersion);
    }

    public static ClinicalImageMetadataDto ToDto(ClinicalImageMetadataRecord r) => new(
        r.ImageId, r.PatientId, r.VisitId, r.Modality, r.ContentType,
        r.ByteLength, r.Sha256Hex, r.IsForPresentation, r.SyntheticStorageKey,
        r.LinkCorrectionReason, r.UploadedByAccountId, r.UploadedUtc);
}
