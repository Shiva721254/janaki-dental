using System.Reflection;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcFasttrackR01RescheduleTests
{
    private static readonly DateOnly Day = new(2026, 12, 27);
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 4, 15, 0, TimeSpan.Zero);
    private static readonly Guid PatientId = Guid.Parse("00000000-0000-0000-0000-000000000221");
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public void AlternativesAvoidOriginalAndOtherVisibleChairConflicts()
    {
        var original = Row();
        var other = Row(2);
        var rows = new[] { original, other };
        var choices = Choices(original, rows, 2);
        Assert.InRange(choices.Length, 1, 6);
        Assert.Equal(new JdcV16SlotCandidate(3, 600), choices[0]);
        Assert.DoesNotContain(new JdcV16SlotCandidate(1, 600), choices);
        Assert.All(choices, choice => Assert.Equal(JdcV17RescheduleOutcome.NoVisibleConflict,
            JdcV17ReschedulePreview.Review(Day, choice.Chair, choice.Minute, original.AppointmentId, Patients(), rows)));
    }

    [Fact]
    public void OriginalAppointmentIsRemovedFromProposalOverlapCheck()
    {
        var original = Row() with { StartUtc = Start.AddMinutes(15), EndUtc = Start.AddMinutes(45) };
        var choices = Choices(original, [original], 2);
        var overlappingOriginal = new JdcV16SlotCandidate(1, 600);
        Assert.Contains(overlappingOriginal, choices);
        Assert.Equal(JdcV17RescheduleOutcome.NoVisibleConflict,
            JdcV17ReschedulePreview.Review(Day, 1, 600, original.AppointmentId, Patients(), [original]));
    }

    [Fact]
    public void InvalidOrAmbiguousScopeOffersNoAlternatives()
    {
        var original = Row();
        Assert.Empty(Choices(original, [original, original], 1));
        Assert.Empty(Choices(original, [original with { Status = AppointmentStatus.Completed }], 1));
        Assert.Empty(Choices(original, [original], 4));
        Assert.Empty(JdcV17ReschedulePreview.Alternatives(Day, 1, 600, original.AppointmentId, [], [original]));
        Assert.Empty(JdcV17ReschedulePreview.Alternatives(Day, 1, 600, original.AppointmentId, [Patients()[0] with { IsActive = false }], [original]));
    }

    [Fact]
    public void SelectingOfferedAlternativeFillsProposalButRequiresSeparateReview()
    {
        var original = Row();
        var draft = Draft([original], original.AppointmentId);
        Invoke(draft, "Review");
        Invoke(draft, "ToggleAlternatives");
        var choice = Assert.IsType<JdcV16SlotCandidate[]>(Value(draft, "alternatives"))[0];
        Invoke(draft, "SelectAlternative", choice);
        AssertDraftFilled(draft, choice);
        Invoke(draft, "Review");
        Assert.Equal(JdcV17RescheduleOutcome.NoVisibleConflict, Value(draft, "review"));
        Assert.Equal(original, Assert.Single(draft.Appointments));
    }

    [Fact]
    public void SnapshotMutationDiscardsOldSuggestionsAndCannotChangeProposal()
    {
        var original = Row();
        var rows = new List<AppointmentDto> { original };
        var draft = Draft(rows, original.AppointmentId);
        Invoke(draft, "ToggleAlternatives");
        rows.Add(Row(2));
        Invoke(draft, "SelectAlternative", new JdcV16SlotCandidate(2, 600));
        AssertUnchanged(draft);
        Assert.Equal(-1, Value(draft, "selectedIndex"));
    }

    [Fact]
    public void SwitchingLinkedAppointmentDiscardsPreviousSuggestions()
    {
        var original = Row();
        var other = Row(2);
        var draft = Draft([original, other], original.AppointmentId);
        Invoke(draft, "ToggleAlternatives");
        Apply(draft, new() { ["ReviewAppointmentId"] = other.AppointmentId });
        Invoke(draft, "SelectAlternative", new JdcV16SlotCandidate(3, 600));
        AssertUnchanged(draft);
    }

    [Fact]
    public void ManualProposalChangeAndUnofferedCandidateClearResults()
    {
        var original = Row();
        var draft = Draft([original], original.AppointmentId);
        Invoke(draft, "ToggleAlternatives");
        Invoke(draft, "SelectAlternative", new JdcV16SlotCandidate(3, 960));
        AssertUnchanged(draft);
        Invoke(draft, "ToggleAlternatives");
        Invoke(draft, "ClearReview");
        Invoke(draft, "SelectAlternative", new JdcV16SlotCandidate(2, 600));
        AssertUnchanged(draft);
    }

    private static void AssertDraftFilled(JdcV17RescheduleDraft draft, JdcV16SlotCandidate choice)
    {
        Assert.Equal(choice.Chair, Value(draft, "chair"));
        Assert.Equal(choice.Minute, Value(draft, "minute"));
        Assert.Null(Value(draft, "review"));
        Assert.Null(Value(draft, "alternatives"));
        Assert.Equal(true, Value(draft, "focusReview"));
    }

    private static void AssertUnchanged(JdcV17RescheduleDraft draft)
    {
        Assert.Equal(1, Value(draft, "chair"));
        Assert.Equal(600, Value(draft, "minute"));
        Assert.Null(Value(draft, "review"));
        Assert.Null(Value(draft, "alternatives"));
    }

    private static JdcV17RescheduleDraft Draft(IReadOnlyList<AppointmentDto> rows, Guid id)
    {
        var draft = new JdcV17RescheduleDraft();
        Apply(draft, new() { ["Patients"] = Patients(), ["Appointments"] = rows, ["ClinicDate"] = Day, ["ReviewAppointmentId"] = id });
        return draft;
    }

    private static void Apply(JdcV17RescheduleDraft draft, Dictionary<string, object?> parameters)
    {
        ParameterView.FromDictionary(parameters).SetParameterProperties(draft);
        Invoke(draft, "OnParametersSet");
    }

    private static JdcV16SlotCandidate[] Choices(AppointmentDto original, AppointmentDto[] rows, int chair) =>
        JdcV17ReschedulePreview.Alternatives(Day, chair, 600, original.AppointmentId, Patients(), rows);

    private static object? Invoke(JdcV17RescheduleDraft draft, string name, params object?[] args) =>
        draft.GetType().GetMethod(name, PrivateInstance)!.Invoke(draft, args);

    private static object? Value(JdcV17RescheduleDraft draft, string name) =>
        draft.GetType().GetField(name, PrivateInstance)!.GetValue(draft);

    private static PatientDetailsDto[] Patients() =>
        [new(PatientId, "DEMO-R01", "Synthetic patient", null, null, string.Empty, true, 1, Start, Start)];

    private static AppointmentDto Row(int chair = 1) =>
        new(Guid.NewGuid(), PatientId, Guid.NewGuid(), null, chair, Start, Start.AddMinutes(30), AppointmentStatus.Scheduled, 1);
}
