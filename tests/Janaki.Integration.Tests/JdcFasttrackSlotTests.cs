using System.Reflection;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcFasttrackSlotTests
{
    private static readonly Guid PatientId = Guid.Parse("00000000-0000-0000-0000-000000000221");
    private static readonly DateOnly Day = new(2026, 12, 27);
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 4, 15, 0, TimeSpan.Zero);
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public void NearbyAlternativesHaveDeterministicOrderAndBound()
    {
        var alternatives = JdcV16SlotPreview.Alternatives(Day, 1, 600, [Patient()], [Row()]);
        Assert.Equal(new JdcV16SlotCandidate[]
        {
            new(2, 600), new(3, 600), new(1, 570), new(1, 630), new(2, 570), new(3, 570)
        }, alternatives);
        Assert.DoesNotContain(new JdcV16SlotCandidate(1, 600), alternatives);
    }

    [Theory]
    [InlineData(AppointmentStatus.Scheduled)]
    [InlineData(AppointmentStatus.Completed)]
    public void EveryAlternativeRejectsVisibleBlockingRows(string status)
    {
        var patients = new[] { Patient() };
        var rows = new[] { Row(status: status), Row(2, status: status), Row(1, 30, status) };
        var alternatives = JdcV16SlotPreview.Alternatives(Day, 3, 600, patients, rows);
        Assert.Equal(6, alternatives.Length);
        Assert.All(alternatives, candidate => Assert.Equal(JdcV16SlotReview.NoVisibleConflict,
            JdcV16SlotPreview.Review(Day, candidate.Chair, candidate.Minute, patients, rows)));
        Assert.DoesNotContain(new JdcV16SlotCandidate(2, 600), alternatives);
        Assert.DoesNotContain(new JdcV16SlotCandidate(1, 630), alternatives);
    }

    [Theory]
    [InlineData(AppointmentStatus.Cancelled)]
    [InlineData(AppointmentStatus.NoShow)]
    public void TerminalNonBlockingAppointmentDoesNotHideAlternative(string status)
    {
        var alternatives = JdcV16SlotPreview.Alternatives(Day, 1, 600, [Patient()], [Row(2, status: status)]);
        Assert.Equal(new JdcV16SlotCandidate(2, 600), alternatives[0]);
    }

    [Fact]
    public void NoAlternativesWhenAllDemoChairsHaveVisibleOverlap()
    {
        var rows = Enumerable.Range(1, 3).Select(chair => Row(chair) with
        {
            StartUtc = Start.AddHours(-1),
            EndUtc = Start.AddHours(6.5)
        }).ToArray();
        Assert.Empty(JdcV16SlotPreview.Alternatives(Day, 1, 600, [Patient()], rows));
    }

    [Theory]
    [InlineData(0, 600)]
    [InlineData(1, 601)]
    [InlineData(3, 990)]
    public void InvalidRequestedSlotCannotSuggestAlternatives(int chair, int minute) =>
        Assert.Empty(JdcV16SlotPreview.Alternatives(Day, chair, minute, [Patient()], []));

    [Fact]
    public void AlternativesRequireAnExactActiveNonemptyPatient()
    {
        Assert.Empty(JdcV16SlotPreview.Alternatives(Day, 1, 600, [], []));
        Assert.Empty(JdcV16SlotPreview.Alternatives(Day, 1, 600, [Patient(), Patient()], []));
        Assert.Empty(JdcV16SlotPreview.Alternatives(Day, 1, 600, [Patient() with { IsActive = false }], []));
        Assert.Empty(JdcV16SlotPreview.Alternatives(Day, 1, 600, [Patient() with { PatientId = Guid.Empty }], []));
    }

    [Theory]
    [InlineData(540)]
    [InlineData(960)]
    public void AlternativesRemainInFixedDemoRange(int minute)
    {
        var alternatives = JdcV16SlotPreview.Alternatives(Day, 1, minute, [Patient()], []);
        Assert.All(alternatives, candidate => Assert.InRange(candidate.Chair, 1, 3));
        Assert.All(alternatives, candidate => Assert.InRange(candidate.Minute, 540, 960));
        Assert.All(alternatives, candidate => Assert.Equal(0, candidate.Minute % 30));
        Assert.DoesNotContain(new JdcV16SlotCandidate(1, minute), alternatives);
    }

    [Fact]
    public void ExplicitAlternativeSelectionFillsDraftButDoesNotPerformReview()
    {
        var draft = Draft([Patient()], [Row()]);
        Invoke(draft, "Review");
        Assert.Equal(JdcV16SlotReview.VisibleConflict, Field<JdcV16SlotReview?>(draft, "review"));
        Invoke(draft, "ToggleAlternatives");
        Invoke(draft, "SelectAlternative", new JdcV16SlotCandidate(2, 600));
        Assert.Equal(2, Field<int>(draft, "chair"));
        Assert.Equal(600, Field<int>(draft, "minute"));
        AssertCleared(draft);
        Invoke(draft, "Review");
        Assert.Equal(JdcV16SlotReview.NoVisibleConflict, Field<JdcV16SlotReview?>(draft, "review"));
    }

    [Fact]
    public void NonDisplayedCandidateCannotChangeDraft()
    {
        var draft = Draft([Patient()], [Row()]);
        Invoke(draft, "ToggleAlternatives");
        Assert.NotEmpty(Alternatives(draft)!);
        Invoke(draft, "SelectAlternative", new JdcV16SlotCandidate(3, 960));
        Assert.Equal(1, Field<int>(draft, "chair"));
        Assert.Equal(600, Field<int>(draft, "minute"));
        AssertCleared(draft);
    }

    [Fact]
    public void InputChangeClearsAlternativesAndReview()
    {
        var draft = Draft([Patient()], [Row()]);
        Invoke(draft, "Review");
        Invoke(draft, "ToggleAlternatives");
        Invoke(draft, "ClearReview");
        AssertCleared(draft);
        Invoke(draft, "SelectAlternative", new JdcV16SlotCandidate(2, 600));
        Assert.Equal(1, Field<int>(draft, "chair"));
    }

    [Fact]
    public void SnapshotMutationInvalidatesDisplayedCandidateAtClickTime()
    {
        var patients = new[] { Patient() };
        var rows = new List<AppointmentDto> { Row() };
        var draft = Draft(patients, rows);
        Invoke(draft, "Review");
        Invoke(draft, "ToggleAlternatives");
        rows.Add(Row(2));
        Invoke(draft, "SelectAlternative", new JdcV16SlotCandidate(2, 600));
        Assert.Equal(1, Field<int>(draft, "chair"));
        AssertCleared(draft);
    }

    [Fact]
    public void FocusChangeClearsUnlinkedAlternativesWithoutErasingExistingReview()
    {
        var patients = new[] { Patient() };
        var rows = new[] { Row() };
        var draft = Draft(patients, rows);
        Invoke(draft, "Review");
        Invoke(draft, "ToggleAlternatives");
        Configure(draft, patients, rows, Day, PatientId);
        Assert.Null(Alternatives(draft));
        Assert.Equal(JdcV16SlotReview.VisibleConflict, Field<JdcV16SlotReview?>(draft, "review"));
    }

    [Fact]
    public void DateChangeClearsAlternativesAndReview()
    {
        var patients = new[] { Patient() };
        var rows = new[] { Row() };
        var draft = Draft(patients, rows);
        Invoke(draft, "Review");
        Invoke(draft, "ToggleAlternatives");
        Configure(draft, patients, rows, Day.AddDays(1), null);
        AssertCleared(draft);
    }

    private static JdcV16AppointmentDraft Draft(IReadOnlyList<PatientDetailsDto> patients, IReadOnlyList<AppointmentDto> rows)
    {
        var draft = new JdcV16AppointmentDraft();
        Configure(draft, patients, rows, Day, null);
        return draft;
    }

    private static void Configure(JdcV16AppointmentDraft draft, IReadOnlyList<PatientDetailsDto> patients,
        IReadOnlyList<AppointmentDto> rows, DateOnly day, Guid? focused)
    {
        ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            ["Patients"] = patients,
            ["Appointments"] = rows,
            ["ClinicDate"] = day,
            ["FocusedPatientId"] = focused
        }).SetParameterProperties(draft);
        Invoke(draft, "OnParametersSet");
    }

    private static void AssertCleared(JdcV16AppointmentDraft draft)
    {
        Assert.Null(Alternatives(draft));
        Assert.Null(Field<JdcV16SlotReview?>(draft, "review"));
    }

    private static JdcV16SlotCandidate[]? Alternatives(JdcV16AppointmentDraft draft) => Field<JdcV16SlotCandidate[]?>(draft, "alternatives");

    private static T Field<T>(JdcV16AppointmentDraft draft, string name) =>
        (T)draft.GetType().GetField(name, PrivateInstance)!.GetValue(draft)!;

    private static void Invoke(JdcV16AppointmentDraft draft, string name, params object?[] args) =>
        draft.GetType().GetMethod(name, PrivateInstance)!.Invoke(draft, args);

    private static PatientDetailsDto Patient() =>
        new(PatientId, "DEMO-221", "Scoped Patient", null, null, string.Empty, true, 1, Start, Start);

    private static AppointmentDto Row(int chair = 1, int minutes = 0, string status = AppointmentStatus.Scheduled) =>
        new(Guid.NewGuid(), PatientId, Guid.NewGuid(), null, chair, Start.AddMinutes(minutes), Start.AddMinutes(minutes + 30), status, 1);
}
