using System.Reflection;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV19PatientJourneyTests
{
    private static readonly Guid PatientId = Guid.Parse("00000000-0000-0000-0000-000000000119");
    private static readonly DateOnly Day = new(2026, 12, 27);
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 4, 15, 0, TimeSpan.Zero);
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    [Theory]
    [InlineData(typeof(JdcV16AppointmentDraft))]
    [InlineData(typeof(JdcV17RescheduleDraft))]
    [InlineData(typeof(JdcV18LifecycleDraft))]
    public void SameSnapshotRetainsAdvisoryReviewAndSelection(Type type)
    {
        var patients = Patients();
        var rows = Rows();
        var component = Reviewed(type, patients, rows);
        var original = ReviewResult(component);
        Configure(component, patients, rows, Day);
        Assert.Equal(original, ReviewResult(component));
        AssertSelection(component, 0);
    }

    [Theory]
    [InlineData(typeof(JdcV16AppointmentDraft))]
    [InlineData(typeof(JdcV17RescheduleDraft))]
    [InlineData(typeof(JdcV18LifecycleDraft))]
    public void FreshPatientSnapshotClearsEvenWhenValuesMatch(Type type)
    {
        var patients = Patients();
        var rows = Rows();
        var component = Reviewed(type, patients, rows);
        Configure(component, patients.ToArray(), rows, Day);
        AssertCleared(component);
    }

    [Theory]
    [InlineData(typeof(JdcV16AppointmentDraft))]
    [InlineData(typeof(JdcV17RescheduleDraft))]
    [InlineData(typeof(JdcV18LifecycleDraft))]
    public void FreshAppointmentSnapshotClearsEvenWhenValuesMatch(Type type)
    {
        var patients = Patients();
        var rows = Rows();
        var component = Reviewed(type, patients, rows);
        Configure(component, patients, rows.ToArray(), Day);
        AssertCleared(component);
    }

    [Theory]
    [InlineData(typeof(JdcV16AppointmentDraft))]
    [InlineData(typeof(JdcV17RescheduleDraft))]
    [InlineData(typeof(JdcV18LifecycleDraft))]
    public void ClinicDateChangeClearsReview(Type type)
    {
        var patients = Patients();
        var rows = Rows();
        var component = Reviewed(type, patients, rows);
        Configure(component, patients, rows, Day.AddDays(1));
        AssertCleared(component);
    }

    [Theory]
    [InlineData(typeof(JdcV16AppointmentDraft))]
    [InlineData(typeof(JdcV17RescheduleDraft))]
    [InlineData(typeof(JdcV18LifecycleDraft))]
    public void InactivePatientClearsReviewEvenWithSameListReference(Type type)
    {
        var patients = Patients();
        var rows = Rows();
        var component = Reviewed(type, patients, rows);
        patients[0] = patients[0] with { IsActive = false };
        Configure(component, patients, rows, Day);
        AssertCleared(component);
    }

    [Theory]
    [InlineData(typeof(JdcV16AppointmentDraft))]
    [InlineData(typeof(JdcV17RescheduleDraft))]
    [InlineData(typeof(JdcV18LifecycleDraft))]
    public void ChangedAppointmentClearsReviewEvenWithSameListReference(Type type)
    {
        var patients = Patients();
        var rows = Rows();
        var component = Reviewed(type, patients, rows);
        rows[0] = rows[0] with { Status = AppointmentStatus.Cancelled, RowVersion = 2 };
        Configure(component, patients, rows, Day);
        AssertCleared(component);
    }

    private static ComponentBase Reviewed(Type type, PatientDetailsDto[] patients, AppointmentDto[] rows)
    {
        var component = (ComponentBase)Activator.CreateInstance(type)!;
        Configure(component, patients, rows, Day);
        SelectionField(component)?.SetValue(component, 0);
        Invoke(component, "Review");
        Assert.NotNull(ReviewResult(component));
        return component;
    }

    private static void Configure(ComponentBase component, PatientDetailsDto[] patients, AppointmentDto[] rows, DateOnly day)
    {
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            ["Patients"] = patients,
            ["Appointments"] = rows,
            ["ClinicDate"] = day
        });
        parameters.SetParameterProperties(component);
        Invoke(component, "OnParametersSet");
    }

    private static void AssertCleared(ComponentBase component)
    {
        Assert.Null(ReviewResult(component));
        AssertSelection(component, -1);
    }

    private static void AssertSelection(ComponentBase component, int expected)
    {
        if (SelectionField(component) is FieldInfo field) Assert.Equal(expected, (int)field.GetValue(component)!);
    }

    private static void Invoke(ComponentBase component, string name) =>
        component.GetType().GetMethod(name, PrivateInstance)!.Invoke(component, null);

    private static FieldInfo? SelectionField(ComponentBase component) =>
        component.GetType().GetField("selectedIndex", PrivateInstance);

    private static object? ReviewResult(ComponentBase component) =>
        component.GetType().GetField("review", PrivateInstance)!.GetValue(component);

    private static PatientDetailsDto[] Patients() =>
        [new(PatientId, "DEMO-119", "Scoped Patient", null, null, string.Empty, true, 1, Start, Start)];

    private static AppointmentDto[] Rows() =>
        [new(Guid.NewGuid(), PatientId, Guid.NewGuid(), Guid.NewGuid(), 1, Start, Start.AddMinutes(30), AppointmentStatus.Scheduled, 1)];
}
