using System.Reflection;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcFasttrackR02DraftTests
{
    private static readonly Guid PatientId = Guid.Parse("00000000-0000-0000-0000-000000000221");
    private static readonly DateOnly Day = new(2026, 12, 27);
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 4, 15, 0, TimeSpan.Zero);
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public void ExplicitReviewDiscardsStaleAppointmentSnapshotInsteadOfComputingNewOutcome()
    {
        var rows = new[] { Row() };
        var draft = Reviewed([Patient()], rows);
        rows[0] = rows[0] with { Status = AppointmentStatus.Cancelled, RowVersion = 2 };
        RejectReviewTwice(draft);
        Invoke(draft, "OnParametersSet");
        AssertCleared(draft);
        Invoke(draft, "Review");
        Assert.Equal(JdcV16SlotReview.NoVisibleConflict, Outcome(draft));
    }

    [Fact]
    public void ExplicitReviewRejectsReplacedPatientRecordWithSameIdentity()
    {
        var patients = new[] { Patient() };
        var draft = Reviewed(patients, [Row()]);
        patients[0] = patients[0] with { RowVersion = 2 };
        Invoke(draft, "Review");
        AssertCleared(draft);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExplicitReviewRejectsFreshCollectionEvenWhenSameValues(bool replacePatients)
    {
        var patients = new[] { Patient() };
        var rows = new[] { Row() };
        var draft = Reviewed(patients, rows);
        if (replacePatients) Set(draft, new() { ["Patients"] = patients.ToArray() });
        else Set(draft, new() { ["Appointments"] = rows.ToArray() });
        Invoke(draft, "Review");
        AssertCleared(draft);
    }

    [Fact]
    public void ExplicitReviewRejectsUnobservedDateChange()
    {
        var draft = Reviewed([Patient()], [Row()]);
        Set(draft, new() { ["ClinicDate"] = Day.AddDays(1) });
        Invoke(draft, "Review");
        AssertCleared(draft);
    }

    [Fact]
    public void ExplicitReviewRejectsUnobservedFocusChangeEvenWhenUnlinked()
    {
        var draft = Reviewed([Patient()], [Row()], link: false);
        Set(draft, new() { ["FocusedPatientId"] = null });
        Invoke(draft, "Review");
        AssertCleared(draft);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MissingOrInactivePatientStillGetsExplicitRequiredPatientOutcome(bool inactive)
    {
        var draft = Reviewed([Patient()], [Row()]);
        PatientDetailsDto[] invalid = inactive ? [Patient() with { IsActive = false }] : [];
        Set(draft, new() { ["Patients"] = invalid });
        Invoke(draft, "Review");
        Assert.Equal(JdcV16SlotReview.ActivePatientRequired, Outcome(draft));
        Assert.Null(Value(draft, "linkedPatientId"));
        Assert.Null(Value(draft, "alternatives"));
    }

    [Fact]
    public void StableReviewPreservesExistingOutcomeAndAlternatives()
    {
        var draft = Reviewed([Patient()], [Row()]);
        var choices = Value(draft, "alternatives");
        Invoke(draft, "Review");
        Assert.Equal(JdcV16SlotReview.VisibleConflict, Outcome(draft));
        Assert.Equal(PatientId, Value(draft, "linkedPatientId"));
        Assert.Same(choices, Value(draft, "alternatives"));
    }

    private static JdcV16AppointmentDraft Reviewed(PatientDetailsDto[] patients, AppointmentDto[] rows, bool link = true)
    {
        var draft = new JdcV16AppointmentDraft();
        Set(draft, new() { ["Patients"] = patients, ["Appointments"] = rows, ["ClinicDate"] = Day, ["FocusedPatientId"] = PatientId });
        Invoke(draft, "OnParametersSet");
        if (link) Invoke(draft, "TogglePatientLink");
        Invoke(draft, "Review");
        Assert.Equal(JdcV16SlotReview.VisibleConflict, Outcome(draft));
        Invoke(draft, "ToggleAlternatives");
        Assert.NotEmpty(Assert.IsType<JdcV16SlotCandidate[]>(Value(draft, "alternatives")));
        return draft;
    }

    private static void AssertCleared(JdcV16AppointmentDraft draft)
    {
        Assert.Null(Outcome(draft));
        Assert.Null(Value(draft, "linkedPatientId"));
        Assert.Null(Value(draft, "alternatives"));
    }

    private static void RejectReviewTwice(JdcV16AppointmentDraft draft)
    {
        Invoke(draft, "Review");
        AssertCleared(draft);
        Invoke(draft, "Review");
        AssertCleared(draft);
    }

    private static void Set(JdcV16AppointmentDraft draft, Dictionary<string, object?> values) =>
        ParameterView.FromDictionary(values).SetParameterProperties(draft);

    private static void Invoke(JdcV16AppointmentDraft draft, string name) =>
        draft.GetType().GetMethod(name, PrivateInstance)!.Invoke(draft, null);

    private static object? Value(JdcV16AppointmentDraft draft, string name) =>
        draft.GetType().GetField(name, PrivateInstance)!.GetValue(draft);

    private static JdcV16SlotReview? Outcome(JdcV16AppointmentDraft draft) => (JdcV16SlotReview?)Value(draft, "review");

    private static PatientDetailsDto Patient() =>
        new(PatientId, "DEMO-221", "Scoped Patient", null, null, string.Empty, true, 1, Start, Start);

    private static AppointmentDto Row() => new(Guid.NewGuid(), PatientId, Guid.NewGuid(), null,
        1, Start, Start.AddMinutes(30), AppointmentStatus.Scheduled, 1);
}
