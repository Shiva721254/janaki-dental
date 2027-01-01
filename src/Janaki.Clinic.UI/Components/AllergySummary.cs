using Janaki.Contracts;

namespace Janaki.Clinic.UI.Components;

public enum AllergyState
{
    Present,
    NoneReported,
    Unknown,
    NotRecorded,
    Unavailable
}

/// <summary>What staff must see about a patient's allergies before treating. Silence is never used to mean "none".</summary>
public sealed record AllergySummary(AllergyState State, string Text)
{
    private const string NotRecordedText = "Not recorded yet. Ask the patient before treatment.";
    private const string UnknownText = "Unknown. Ask the patient before treatment.";

    public static AllergySummary Unavailable { get; } =
        new(AllergyState.Unavailable, "Could not be loaded. Do not assume there are none.");

    public static AllergySummary From(IReadOnlyList<MedicalHistoryEntryDto> history)
    {
        var current = CurrentEntries(history, ClinicalHistoryCategory.Allergies);
        if (current.Count == 0) return new(AllergyState.NotRecorded, NotRecordedText);
        var present = current.Where(e => e.Status == ClinicalHistoryStatus.Present).ToArray();
        return present.Length > 0 ? FromPresent(present, current[0]) : FromLatest(current[0]);
    }

    /// <summary>Entries not replaced by a later reconciliation, newest first.</summary>
    public static IReadOnlyList<MedicalHistoryEntryDto> CurrentEntries(
        IReadOnlyList<MedicalHistoryEntryDto> history, string category)
    {
        var replaced = history.Where(e => e.ReconcilesEntryId.HasValue).Select(e => e.ReconcilesEntryId!.Value).ToHashSet();
        return history
            .Where(e => e.Category == category && !replaced.Contains(e.EntryId))
            .OrderByDescending(e => e.RecordedUtc)
            .ToArray();
    }

    private static AllergySummary FromPresent(MedicalHistoryEntryDto[] present, MedicalHistoryEntryDto latest)
    {
        var text = string.Join("; ", present.Select(e => e.Summary));
        var conflict = latest.Status == ClinicalHistoryStatus.Present
            ? string.Empty
            : " (a later entry says something else: check with the patient)";
        return new(AllergyState.Present, text + conflict);
    }

    private static AllergySummary FromLatest(MedicalHistoryEntryDto latest) => latest.Status switch
    {
        ClinicalHistoryStatus.NoneReported =>
            new(AllergyState.NoneReported, $"None reported ({ClinicalDisplayHelper.FormatUtc(latest.RecordedUtc)})."),
        ClinicalHistoryStatus.NotAsked => new(AllergyState.NotRecorded, NotRecordedText),
        _ => new(AllergyState.Unknown, UnknownText)
    };
}
