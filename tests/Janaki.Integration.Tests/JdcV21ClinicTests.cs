using System.Reflection;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV21ClinicTests
{
    private static readonly Guid PatientId = Guid.Parse("00000000-0000-0000-0000-000000000221");
    private static readonly DateOnly Day = new(2026, 12, 27);
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 4, 15, 0, TimeSpan.Zero);
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public void FocusAloneDoesNotLinkOrEraseUnlinkedReview()
    {
        var patients = new[] { Patient() };
        var rows = new[] { Row() };
        var component = Draft(patients, rows, null);
        Review(component);
        Configure(component, patients, rows, Day, PatientId);
        Assert.Null(Linked(component));
        Assert.Equal(JdcV16SlotReview.VisibleConflict, Outcome(component));
    }

    [Fact]
    public void ExplicitLinkAndUnlinkClearReviewAndRetainSlotValidation()
    {
        var component = Draft([Patient()], [Row()], PatientId);
        Review(component);
        Toggle(component);
        Assert.Equal(PatientId, Linked(component));
        Assert.Null(Outcome(component));
        Review(component);
        Assert.Equal(JdcV16SlotReview.VisibleConflict, Outcome(component));
        Toggle(component);
        Assert.Null(Linked(component));
        Assert.Null(Outcome(component));
    }

    [Fact]
    public void SameSnapshotRetainsExplicitLinkAndReview()
    {
        var patients = new[] { Patient() };
        var rows = new[] { Row() };
        var component = LinkedDraft(patients, rows);
        Configure(component, patients, rows, Day, PatientId);
        Assert.Equal(PatientId, Linked(component));
        Assert.Equal(JdcV16SlotReview.VisibleConflict, Outcome(component));
    }

    [Fact]
    public void LostRegistryFocusClearsLinkAndReview()
    {
        var patients = new[] { Patient() };
        var rows = new[] { Row() };
        var component = LinkedDraft(patients, rows);
        Configure(component, patients, rows, Day, null);
        AssertCleared(component);
        Configure(component, patients, rows, Day, PatientId);
        AssertCleared(component);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FreshSnapshotCannotReuseExplicitLink(bool replacePatients)
    {
        var patients = new[] { Patient() };
        var rows = new[] { Row() };
        var component = LinkedDraft(patients, rows);
        Configure(component, replacePatients ? patients.ToArray() : patients,
            replacePatients ? rows : rows.ToArray(), Day, PatientId);
        AssertCleared(component);
    }

    [Fact]
    public void DayChangeClearsExplicitLink()
    {
        var patients = new[] { Patient() };
        var rows = new[] { Row() };
        var component = LinkedDraft(patients, rows);
        Configure(component, patients, rows, Day.AddDays(1), PatientId);
        AssertCleared(component);
    }

    [Fact]
    public void InPlaceInvalidationClearsExplicitLink()
    {
        var patients = new[] { Patient() };
        var rows = new[] { Row() };
        var component = LinkedDraft(patients, rows);
        patients[0] = patients[0] with { IsActive = false };
        Configure(component, patients, rows, Day, PatientId);
        AssertCleared(component);
    }

    [Fact]
    public void ReviewRevalidatesLinkedIdentityBeforeAdvisoryCalculation()
    {
        var patients = new[] { Patient() };
        var component = LinkedDraft(patients, [Row()]);
        patients[0] = patients[0] with { PatientId = Guid.NewGuid() };
        Review(component);
        AssertCleared(component);
    }

    [Fact]
    public void IneligibleFocusCannotLink()
    {
        AssertCannotLink([], PatientId);
        AssertCannotLink([Patient() with { IsActive = false }], PatientId);
        AssertCannotLink([Patient() with { PatientId = Guid.Empty }], Guid.Empty);
        AssertCannotLink([Patient(), Patient()], PatientId);
        AssertCannotLink([Patient()], Guid.NewGuid());
        AssertCannotLink([Patient()], null);
    }

    private static void AssertCannotLink(PatientDetailsDto[] patients, Guid? focused)
    {
        var component = Draft(patients, [Row()], focused);
        Toggle(component);
        Assert.Null(Linked(component));
    }

    private static JdcV16AppointmentDraft LinkedDraft(PatientDetailsDto[] patients, AppointmentDto[] rows)
    {
        var component = Draft(patients, rows, PatientId);
        Toggle(component);
        Review(component);
        Assert.Equal(PatientId, Linked(component));
        return component;
    }

    private static JdcV16AppointmentDraft Draft(PatientDetailsDto[] patients, AppointmentDto[] rows, Guid? focus)
    {
        var component = new JdcV16AppointmentDraft();
        Configure(component, patients, rows, Day, focus);
        return component;
    }

    private static void Configure(JdcV16AppointmentDraft component, PatientDetailsDto[] patients,
        AppointmentDto[] rows, DateOnly day, Guid? focus)
    {
        ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            ["Patients"] = patients,
            ["Appointments"] = rows,
            ["ClinicDate"] = day,
            ["FocusedPatientId"] = focus
        }).SetParameterProperties(component);
        Invoke(component, "OnParametersSet");
    }

    private static void AssertCleared(JdcV16AppointmentDraft component)
    {
        Assert.Null(Linked(component));
        Assert.Null(Outcome(component));
    }

    private static Guid? Linked(JdcV16AppointmentDraft component) => (Guid?)Field(component, "linkedPatientId");
    private static JdcV16SlotReview? Outcome(JdcV16AppointmentDraft component) => (JdcV16SlotReview?)Field(component, "review");
    private static object? Field(JdcV16AppointmentDraft component, string name) =>
        component.GetType().GetField(name, PrivateInstance)!.GetValue(component);
    private static void Invoke(JdcV16AppointmentDraft component, string method) =>
        component.GetType().GetMethod(method, PrivateInstance)!.Invoke(component, null);
    private static void Toggle(JdcV16AppointmentDraft component) => Invoke(component, "TogglePatientLink");
    private static void Review(JdcV16AppointmentDraft component) => Invoke(component, "Review");

    private static PatientDetailsDto Patient() =>
        new(PatientId, "DEMO-221", "Scoped Patient", null, null, string.Empty, true, 1, Start, Start);
    private static AppointmentDto Row() => new(Guid.NewGuid(), PatientId, Guid.NewGuid(), null,
        1, Start, Start.AddMinutes(30), AppointmentStatus.Scheduled, 1);
}
