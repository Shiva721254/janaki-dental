namespace Janaki.Contracts;

public static class ClinicalHistoryStatus
{
    public const string NotAsked = "not_asked";
    public const string Unknown = "unknown";
    public const string NoneReported = "none_reported";
    public const string Present = "present";
}

public static class ClinicalHistoryCategory
{
    public const string Allergies = "allergies";
    public const string MedicalConditions = "medical_conditions";
    public const string Medications = "medications";
    public const string DentalHistory = "dental_history";
    public const string ChiefComplaint = "chief_complaint";
}

public static class ChartFindingKind
{
    public const string Observed = "observed";
    public const string Completed = "completed";
    public const string Absent = "absent";
    public const string Unknown = "unknown";
}

public static class ClinicalVisitStatus
{
    public const string Draft = "draft";
    public const string Finalized = "finalized";
}

public static class TreatmentPlanStepStatus
{
    public const string Planned = "planned";
    public const string InProgress = "in_progress";
    public const string Completed = "completed";
    public const string Cancelled = "cancelled";
}

public sealed record RecordMedicalHistoryRequest(
    Guid EntryId,
    Guid PatientId,
    string Category,
    string Status,
    string Summary,
    string Source,
    DateOnly? ObservedDate = null,
    string? ReasonIfUnknown = null,
    Guid? ReconcilesEntryId = null)
{
    public override string ToString() => $"RecordMedicalHistoryRequest {{ EntryId = {EntryId}, PatientId = {PatientId}, Category = {Category}, Status = {Status} }}";
}

public sealed record MedicalHistoryEntryRecord(
    Guid EntryId,
    Guid PatientId,
    string Category,
    string Status,
    string Summary,
    string Source,
    DateOnly? ObservedDate,
    string? ReasonIfUnknown,
    Guid? ReconcilesEntryId,
    Guid RecordedByAccountId,
    DateTimeOffset RecordedUtc)
{
    public override string ToString() => $"MedicalHistoryEntryRecord {{ EntryId = {EntryId}, PatientId = {PatientId}, Category = {Category}, Status = {Status} }}";
}

public sealed record MedicalHistoryEntryDto(
    Guid EntryId,
    Guid PatientId,
    string Category,
    string Status,
    string Summary,
    string Source,
    DateOnly? ObservedDate,
    string? ReasonIfUnknown,
    Guid? ReconcilesEntryId,
    Guid RecordedByAccountId,
    DateTimeOffset RecordedUtc)
{
    public override string ToString() => $"MedicalHistoryEntryDto {{ EntryId = {EntryId}, PatientId = {PatientId}, Category = {Category}, Status = {Status} }}";
}

public sealed record RecordDentalChartEntryRequest(
    Guid EntryId,
    Guid PatientId,
    int FdiToothNumber,
    string Surface,
    string FindingKind,
    string FindingLabel,
    string Notes,
    Guid? CorrectsEntryId = null,
    string? CorrectionReason = null)
{
    public override string ToString() => $"RecordDentalChartEntryRequest {{ EntryId = {EntryId}, PatientId = {PatientId}, Tooth = {FdiToothNumber}, Kind = {FindingKind} }}";
}

public sealed record DentalChartEntryRecord(
    Guid EntryId,
    Guid PatientId,
    int FdiToothNumber,
    bool IsPrimaryTooth,
    string Surface,
    string FindingKind,
    string FindingLabel,
    string Notes,
    Guid? CorrectsEntryId,
    string? CorrectionReason,
    Guid RecordedByAccountId,
    DateTimeOffset RecordedUtc)
{
    public override string ToString() => $"DentalChartEntryRecord {{ EntryId = {EntryId}, PatientId = {PatientId}, Tooth = {FdiToothNumber}, Kind = {FindingKind} }}";
}

public sealed record DentalChartEntryDto(
    Guid EntryId,
    Guid PatientId,
    int FdiToothNumber,
    bool IsPrimaryTooth,
    string Surface,
    string FindingKind,
    string FindingLabel,
    string Notes,
    Guid? CorrectsEntryId,
    string? CorrectionReason,
    Guid RecordedByAccountId,
    DateTimeOffset RecordedUtc)
{
    public override string ToString() => $"DentalChartEntryDto {{ EntryId = {EntryId}, PatientId = {PatientId}, Tooth = {FdiToothNumber}, Kind = {FindingKind} }}";
}

public sealed record CreateClinicalVisitRequest(
    Guid VisitId,
    Guid PatientId,
    Guid? AppointmentId,
    string Diagnosis,
    string TreatmentSummary,
    string ClinicalNotes,
    string? PaperProvenance = null,
    DateOnly? PaperRecordedDate = null)
{
    public override string ToString() => $"CreateClinicalVisitRequest {{ VisitId = {VisitId}, PatientId = {PatientId} }}";
}

public sealed record UpdateClinicalVisitDraftRequest(
    long ExpectedRowVersion,
    string Diagnosis,
    string TreatmentSummary,
    string ClinicalNotes)
{
    public override string ToString() => $"UpdateClinicalVisitDraftRequest {{ ExpectedRowVersion = {ExpectedRowVersion} }}";
}

public sealed record FinalizeClinicalVisitRequest(long ExpectedRowVersion);

public sealed record AppendVisitAmendmentRequest(
    Guid AmendmentId,
    string Reason,
    string Diagnosis,
    string TreatmentSummary,
    string ClinicalNotes)
{
    public override string ToString() => $"AppendVisitAmendmentRequest {{ AmendmentId = {AmendmentId} }}";
}

public sealed record ClinicalVisitRecord(
    Guid VisitId,
    Guid PatientId,
    Guid? AppointmentId,
    string Status,
    string Diagnosis,
    string TreatmentSummary,
    string ClinicalNotes,
    string? PaperProvenance,
    DateOnly? PaperRecordedDate,
    Guid? AmendsVisitId,
    string? AmendmentReason,
    Guid AuthorAccountId,
    DateTimeOffset CreatedUtc,
    DateTimeOffset? FinalizedUtc,
    long RowVersion)
{
    public override string ToString() => $"ClinicalVisitRecord {{ VisitId = {VisitId}, PatientId = {PatientId}, Status = {Status} }}";
}

public sealed record ClinicalVisitDto(
    Guid VisitId,
    Guid PatientId,
    Guid? AppointmentId,
    string Status,
    string Diagnosis,
    string TreatmentSummary,
    string ClinicalNotes,
    string? PaperProvenance,
    DateOnly? PaperRecordedDate,
    Guid? AmendsVisitId,
    string? AmendmentReason,
    Guid AuthorAccountId,
    DateTimeOffset CreatedUtc,
    DateTimeOffset? FinalizedUtc,
    long RowVersion)
{
    public override string ToString() => $"ClinicalVisitDto {{ VisitId = {VisitId}, PatientId = {PatientId}, Status = {Status} }}";
}

public sealed record TreatmentPlanStepInput(
    Guid StepId,
    int SequenceOrder,
    Guid? TreatmentId,
    int? FdiToothNumber,
    string Description,
    decimal EstimatedFeeNpr);

public sealed record CreateTreatmentPlanRequest(
    Guid PlanId,
    Guid PatientId,
    string Title,
    IReadOnlyList<TreatmentPlanStepInput> Steps);

public sealed record UpdateTreatmentPlanStepRequest(string Status, string? Notes = null);

public sealed record TreatmentPlanStepRecord(
    Guid StepId,
    int SequenceOrder,
    Guid? TreatmentId,
    int? FdiToothNumber,
    string Description,
    decimal EstimatedFeeNpr,
    string Status,
    string? Notes,
    DateTimeOffset UpdatedUtc);

public sealed record TreatmentPlanRecord(
    Guid PlanId,
    Guid PatientId,
    string Title,
    IReadOnlyList<TreatmentPlanStepRecord> Steps,
    Guid CreatedByAccountId,
    DateTimeOffset CreatedUtc,
    long RowVersion);

public sealed record TreatmentPlanDto(
    Guid PlanId,
    Guid PatientId,
    string Title,
    IReadOnlyList<TreatmentPlanStepRecord> Steps,
    int CompletedSteps,
    int TotalSteps,
    decimal EstimatedTotalNpr,
    Guid CreatedByAccountId,
    DateTimeOffset CreatedUtc,
    long RowVersion);

public sealed record RegisterClinicalImageRequest(
    Guid ImageId,
    Guid PatientId,
    Guid? VisitId,
    string Modality,
    string ContentType,
    long ByteLength,
    string Sha256Hex,
    bool IsForPresentation,
    string SyntheticStorageKey)
{
    public override string ToString() => $"RegisterClinicalImageRequest {{ ImageId = {ImageId}, PatientId = {PatientId}, Modality = {Modality} }}";
}

public sealed record CorrectClinicalImageLinkRequest(Guid? NewVisitId, string Reason);

public sealed record ClinicalImageMetadataRecord(
    Guid ImageId,
    Guid PatientId,
    Guid? VisitId,
    string Modality,
    string ContentType,
    long ByteLength,
    string Sha256Hex,
    bool IsForPresentation,
    string SyntheticStorageKey,
    string? LinkCorrectionReason,
    Guid UploadedByAccountId,
    DateTimeOffset UploadedUtc);

public sealed record ClinicalImageMetadataDto(
    Guid ImageId,
    Guid PatientId,
    Guid? VisitId,
    string Modality,
    string ContentType,
    long ByteLength,
    string Sha256Hex,
    bool IsForPresentation,
    string SyntheticStorageKey,
    string? LinkCorrectionReason,
    Guid UploadedByAccountId,
    DateTimeOffset UploadedUtc);

public sealed record ClinicalMutationResult<T>(string Outcome, T? Data = default, string? Detail = null);

public interface IClinicalImageStoragePort
{
    Task<bool> VerifySyntheticObjectIntegrityAsync(string storageKey, string expectedSha256Hex, CancellationToken cancellationToken);
}

public interface IClinicalRepository
{
    Task<IReadOnlyList<MedicalHistoryEntryRecord>> ListMedicalHistoryAsync(Guid patientId, CancellationToken cancellationToken);
    Task<MedicalHistoryEntryRecord?> FindMedicalHistoryAsync(Guid entryId, CancellationToken cancellationToken);
    Task<bool> TryInsertMedicalHistoryAsync(MedicalHistoryEntryRecord entry, CancellationToken cancellationToken);

    Task<IReadOnlyList<DentalChartEntryRecord>> ListDentalChartAsync(Guid patientId, CancellationToken cancellationToken);
    Task<DentalChartEntryRecord?> FindDentalChartEntryAsync(Guid entryId, CancellationToken cancellationToken);
    Task<bool> TryInsertDentalChartEntryAsync(DentalChartEntryRecord entry, CancellationToken cancellationToken);

    Task<IReadOnlyList<ClinicalVisitRecord>> ListVisitsAsync(Guid patientId, CancellationToken cancellationToken);
    Task<ClinicalVisitRecord?> FindVisitAsync(Guid visitId, CancellationToken cancellationToken);
    Task<bool> TryInsertVisitAsync(ClinicalVisitRecord visit, CancellationToken cancellationToken);
    Task<bool> TryUpdateVisitAsync(ClinicalVisitRecord visit, long expectedRowVersion, CancellationToken cancellationToken);

    Task<IReadOnlyList<TreatmentPlanRecord>> ListTreatmentPlansAsync(Guid patientId, CancellationToken cancellationToken);
    Task<TreatmentPlanRecord?> FindTreatmentPlanAsync(Guid planId, CancellationToken cancellationToken);
    Task<bool> TryInsertTreatmentPlanAsync(TreatmentPlanRecord plan, CancellationToken cancellationToken);
    Task<bool> TryUpdateTreatmentPlanAsync(TreatmentPlanRecord plan, long expectedRowVersion, CancellationToken cancellationToken);

    Task<IReadOnlyList<ClinicalImageMetadataRecord>> ListImagesAsync(Guid patientId, CancellationToken cancellationToken);
    Task<ClinicalImageMetadataRecord?> FindImageAsync(Guid imageId, CancellationToken cancellationToken);
    Task<bool> TryInsertImageAsync(ClinicalImageMetadataRecord image, CancellationToken cancellationToken);
    Task<bool> TryUpdateImageLinkAsync(Guid imageId, Guid? visitId, string reason, CancellationToken cancellationToken);
}

public interface IClinicalManagementPort
{
    Task<IReadOnlyList<MedicalHistoryEntryDto>> ListMedicalHistoryAsync(Guid actorAccountId, Guid patientId, CancellationToken cancellationToken);
    Task<ClinicalMutationResult<MedicalHistoryEntryDto>> RecordMedicalHistoryAsync(Guid actorAccountId, RecordMedicalHistoryRequest request, CancellationToken cancellationToken);

    Task<IReadOnlyList<DentalChartEntryDto>> ListDentalChartAsync(Guid actorAccountId, Guid patientId, CancellationToken cancellationToken);
    Task<ClinicalMutationResult<DentalChartEntryDto>> RecordDentalChartEntryAsync(Guid actorAccountId, RecordDentalChartEntryRequest request, CancellationToken cancellationToken);

    Task<IReadOnlyList<ClinicalVisitDto>> ListVisitsAsync(Guid actorAccountId, Guid patientId, CancellationToken cancellationToken);
    Task<ClinicalMutationResult<ClinicalVisitDto>> CreateVisitAsync(Guid actorAccountId, CreateClinicalVisitRequest request, CancellationToken cancellationToken);
    Task<ClinicalMutationResult<ClinicalVisitDto>> UpdateVisitDraftAsync(Guid actorAccountId, Guid visitId, UpdateClinicalVisitDraftRequest request, CancellationToken cancellationToken);
    Task<ClinicalMutationResult<ClinicalVisitDto>> FinalizeVisitAsync(Guid actorAccountId, Guid visitId, FinalizeClinicalVisitRequest request, CancellationToken cancellationToken);
    Task<ClinicalMutationResult<ClinicalVisitDto>> AppendVisitAmendmentAsync(Guid actorAccountId, Guid visitId, AppendVisitAmendmentRequest request, CancellationToken cancellationToken);

    Task<IReadOnlyList<TreatmentPlanDto>> ListTreatmentPlansAsync(Guid actorAccountId, Guid patientId, CancellationToken cancellationToken);
    Task<ClinicalMutationResult<TreatmentPlanDto>> CreateTreatmentPlanAsync(Guid actorAccountId, CreateTreatmentPlanRequest request, CancellationToken cancellationToken);
    Task<ClinicalMutationResult<TreatmentPlanDto>> UpdateTreatmentPlanStepAsync(Guid actorAccountId, Guid planId, Guid stepId, UpdateTreatmentPlanStepRequest request, CancellationToken cancellationToken);

    Task<IReadOnlyList<ClinicalImageMetadataDto>> ListImagesAsync(Guid actorAccountId, Guid patientId, CancellationToken cancellationToken);
    Task<ClinicalMutationResult<ClinicalImageMetadataDto>> RegisterImageAsync(Guid actorAccountId, RegisterClinicalImageRequest request, CancellationToken cancellationToken);
    Task<ClinicalMutationResult<ClinicalImageMetadataDto>> CorrectImageLinkAsync(Guid actorAccountId, Guid imageId, CorrectClinicalImageLinkRequest request, CancellationToken cancellationToken);
}
