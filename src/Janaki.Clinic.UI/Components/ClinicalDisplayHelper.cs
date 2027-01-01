using System.Globalization;
using Janaki.Contracts;

namespace Janaki.Clinic.UI.Components;

internal static class ClinicalDisplayHelper
{
    internal static readonly string[] HistoryCategories =
    [
        ClinicalHistoryCategory.Allergies,
        ClinicalHistoryCategory.MedicalConditions,
        ClinicalHistoryCategory.Medications,
        ClinicalHistoryCategory.DentalHistory,
        ClinicalHistoryCategory.ChiefComplaint
    ];

    internal static readonly string[] HistoryStatuses =
    [
        ClinicalHistoryStatus.NotAsked,
        ClinicalHistoryStatus.Unknown,
        ClinicalHistoryStatus.NoneReported,
        ClinicalHistoryStatus.Present
    ];

    internal static readonly string[] StepStatuses =
    [
        TreatmentPlanStepStatus.Planned,
        TreatmentPlanStepStatus.InProgress,
        TreatmentPlanStepStatus.Completed,
        TreatmentPlanStepStatus.Cancelled
    ];

    internal static string CategoryLabel(string category) => category switch
    {
        ClinicalHistoryCategory.Allergies => "Allergies",
        ClinicalHistoryCategory.MedicalConditions => "Medical Conditions",
        ClinicalHistoryCategory.Medications => "Medications",
        ClinicalHistoryCategory.DentalHistory => "Dental History",
        ClinicalHistoryCategory.ChiefComplaint => "Chief Complaint",
        _ => category
    };

    internal static string HistoryStatusLabel(string status) => status switch
    {
        ClinicalHistoryStatus.NotAsked => "Not Asked",
        ClinicalHistoryStatus.Unknown => "Unknown",
        ClinicalHistoryStatus.NoneReported => "None Reported",
        ClinicalHistoryStatus.Present => "Present",
        _ => status
    };

    internal static string HistoryStatusCss(string status) => status switch
    {
        ClinicalHistoryStatus.NotAsked => "status-not-asked",
        ClinicalHistoryStatus.Unknown => "status-unknown",
        ClinicalHistoryStatus.NoneReported => "status-none-reported",
        ClinicalHistoryStatus.Present => "status-present",
        _ => "status-not-asked"
    };

    internal static string StepStatusLabel(string status) => status switch
    {
        TreatmentPlanStepStatus.Planned => "Planned",
        TreatmentPlanStepStatus.InProgress => "In Progress",
        TreatmentPlanStepStatus.Completed => "Completed",
        TreatmentPlanStepStatus.Cancelled => "Cancelled",
        _ => status
    };

    internal static MedicalHistoryEntryDto? LatestForCategory(IReadOnlyList<MedicalHistoryEntryDto> entries, string category) =>
        entries.Where(e => string.Equals(e.Category, category, StringComparison.Ordinal))
            .OrderByDescending(e => e.RecordedUtc)
            .FirstOrDefault();

    internal static string FormatNpr(decimal amount) =>
        $"NPR {amount.ToString("N2", CultureInfo.InvariantCulture)}";

    internal static string FormatBytes(long bytes) => bytes >= 1024
        ? $"{(bytes / 1024.0).ToString("N1", CultureInfo.InvariantCulture)} KB"
        : $"{bytes} B";

    internal static string FormatUtc(DateTimeOffset utc) =>
        utc.ToOffset(TimeSpan.FromMinutes(345)).ToString("dd MMM yyyy HH:mm", CultureInfo.InvariantCulture) + " NPT";
}
