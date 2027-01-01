using Janaki.Contracts;

namespace Janaki.Modules.Clinical;

internal static class ClinicalValidators
{
    private const long MaxImageBytes = 25_000_000L;

    private static readonly HashSet<string> HistoryCategories = new(StringComparer.Ordinal)
    {
        ClinicalHistoryCategory.Allergies, ClinicalHistoryCategory.MedicalConditions,
        ClinicalHistoryCategory.Medications, ClinicalHistoryCategory.DentalHistory,
        ClinicalHistoryCategory.ChiefComplaint
    };

    private static readonly HashSet<string> HistoryStatuses = new(StringComparer.Ordinal)
    {
        ClinicalHistoryStatus.NotAsked, ClinicalHistoryStatus.Unknown,
        ClinicalHistoryStatus.NoneReported, ClinicalHistoryStatus.Present
    };

    private static readonly HashSet<string> ChartSurfaces = new(StringComparer.Ordinal)
    {
        "M", "O", "D", "B", "L", "I", "Full", "Root"
    };

    private static readonly HashSet<string> ChartFindingKinds = new(StringComparer.Ordinal)
    {
        ChartFindingKind.Observed, ChartFindingKind.Completed,
        ChartFindingKind.Absent, ChartFindingKind.Unknown
    };

    private static readonly HashSet<string> StepStatuses = new(StringComparer.Ordinal)
    {
        TreatmentPlanStepStatus.Planned, TreatmentPlanStepStatus.InProgress,
        TreatmentPlanStepStatus.Completed, TreatmentPlanStepStatus.Cancelled
    };

    private static readonly HashSet<string> ImageContentTypes = new(StringComparer.Ordinal)
    {
        "image/png", "image/jpeg", "image/webp", "application/dicom"
    };

    public static bool IsValidFdiTooth(int tooth)
    {
        if (tooth is < 11 or > 85) return false;
        var quadrant = tooth / 10;
        var position = tooth % 10;
        var adult = quadrant is >= 1 and <= 4 && position is >= 1 and <= 8;
        var primary = quadrant is >= 5 and <= 8 && position is >= 1 and <= 5;
        return adult || primary;
    }

    public static bool IsValidStepStatus(string? status) =>
        !string.IsNullOrWhiteSpace(status) && StepStatuses.Contains(status.Trim());

    public static bool IsValidSha256Hex(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var trimmed = value.Trim();
        return trimmed.Length == 64 && trimmed.All(char.IsAsciiHexDigit);
    }

    public static string? ValidateMedicalHistory(RecordMedicalHistoryRequest req)
    {
        if (req.EntryId == Guid.Empty) return "invalid_entry_id";
        if (!HistoryCategories.Contains(TrimEmpty(req.Category))) return "invalid_category";
        var status = TrimEmpty(req.Status);
        if (!HistoryStatuses.Contains(status)) return "invalid_status";
        if (string.IsNullOrWhiteSpace(req.Source)) return "source_required";
        if (status == ClinicalHistoryStatus.Present && string.IsNullOrWhiteSpace(req.Summary))
            return "summary_required_when_present";
        return null;
    }

    public static string? ValidateDentalChart(RecordDentalChartEntryRequest req)
    {
        if (req.EntryId == Guid.Empty) return "invalid_entry_id";
        if (!IsValidFdiTooth(req.FdiToothNumber)) return "invalid_fdi_tooth";
        if (!ChartSurfaces.Contains(TrimEmpty(req.Surface))) return "invalid_surface";
        if (!ChartFindingKinds.Contains(TrimEmpty(req.FindingKind))) return "invalid_finding_kind";
        if (string.IsNullOrWhiteSpace(req.FindingLabel)) return "finding_label_required";
        if (req.CorrectsEntryId.HasValue && string.IsNullOrWhiteSpace(req.CorrectionReason))
            return "correction_reason_required";
        return null;
    }

    public static string? ValidateTreatmentPlan(CreateTreatmentPlanRequest req)
    {
        if (req.PlanId == Guid.Empty) return "invalid_plan_id";
        if (string.IsNullOrWhiteSpace(req.Title)) return "title_required";
        if (req.Steps is null || req.Steps.Count == 0) return "steps_required";
        return ValidateTreatmentPlanSteps(req.Steps);
    }

    public static string? ValidateImage(RegisterClinicalImageRequest req)
    {
        if (req.ImageId == Guid.Empty) return "invalid_image_id";
        if (string.IsNullOrWhiteSpace(req.Modality)) return "modality_required";
        if (!ImageContentTypes.Contains(TrimEmpty(req.ContentType))) return "invalid_content_type";
        if (req.ByteLength is <= 0 or > MaxImageBytes) return "invalid_byte_length";
        if (!IsValidSha256Hex(req.Sha256Hex)) return "invalid_sha256";
        return string.IsNullOrWhiteSpace(req.SyntheticStorageKey) ? "storage_key_required" : null;
    }

    public static string TrimEmpty(string? value) => (value ?? string.Empty).Trim();

    public static string? TrimOrNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? ValidateTreatmentPlanSteps(IReadOnlyList<TreatmentPlanStepInput> steps)
    {
        var seenIds = new HashSet<Guid>();
        var seenOrders = new HashSet<int>();
        foreach (var step in steps)
        {
            var error = ValidateSingleStep(step, seenIds, seenOrders);
            if (error is not null) return error;
        }
        return null;
    }

    private static string? ValidateSingleStep(
        TreatmentPlanStepInput step, HashSet<Guid> seenIds, HashSet<int> seenOrders)
    {
        if (step.StepId == Guid.Empty || !seenIds.Add(step.StepId)) return "invalid_step_id";
        if (step.SequenceOrder <= 0 || !seenOrders.Add(step.SequenceOrder)) return "invalid_sequence_order";
        if (string.IsNullOrWhiteSpace(step.Description)) return "step_description_required";
        if (step.EstimatedFeeNpr < 0m || decimal.Round(step.EstimatedFeeNpr, 2) != step.EstimatedFeeNpr)
            return "invalid_estimated_fee";
        if (step.FdiToothNumber.HasValue && !IsValidFdiTooth(step.FdiToothNumber.Value))
            return "invalid_fdi_tooth";
        return null;
    }
}
