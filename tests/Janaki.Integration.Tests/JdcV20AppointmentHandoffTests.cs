using System.Reflection;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV20AppointmentHandoffTests
{
    private static readonly DateOnly Day = new(2026, 12, 27);
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 4, 15, 0, TimeSpan.Zero);
    private static readonly Guid PatientId = Guid.Parse("00000000-0000-0000-0000-000000000120");
    private const BindingFlags InstancePrivate = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public void DesktopHandoffRequiresBothReviewsToBeEligible()
    {
        var row = Row();
        var rows = new[] { row, Row() with { PatientId = Guid.NewGuid() }, Row() with { Status = AppointmentStatus.Completed },
            Row() with { RowVersion = 0 }, Row() with { RowVersion = long.MaxValue },
            Row() with { EndUtc = Start.AddMinutes(15) }, Row() with { StartUtc = Start.AddDays(1), EndUtc = Start.AddDays(1).AddMinutes(30) } };
        var component = Desktop(Patients(), rows, []);
        Assert.Equal(row.AppointmentId, Assert.Single(ReviewableIds(component)));
    }

    [Fact]
    public void DesktopHandoffRejectsAmbiguousAndInactivePatientScope()
    {
        var row = Row();
        var patients = Patients();
        Assert.Empty(ReviewableIds(Desktop(patients, [row, row], [])));
        Assert.Empty(ReviewableIds(Desktop([], [row], [])));
        Assert.Empty(ReviewableIds(Desktop([patients[0] with { IsActive = false }], [row], [])));
        Assert.Empty(ReviewableIds(Desktop([patients[0], patients[0] with { PatientId = Guid.NewGuid() }], [row], [])));
    }

    [Fact]
    public void EmptyPatientIdentityCannotBeUsedForAdvisoryHandoff()
    {
        var patient = Patients()[0] with { PatientId = Guid.Empty };
        var row = Row() with { PatientId = Guid.Empty };
        Assert.Empty(JdcV17ReschedulePreview.Eligible(Day, [patient], [row]));
        Assert.Empty(JdcV18LifecyclePreview.Eligible(Day, [patient], [row]));
        Assert.Empty(ReviewableIds(Desktop([patient], [row], [])));
    }
    [Fact]
    public async Task DesktopHandoffSelectsClearsAndRejectsInvisibleRow()
    {
        var row = Row();
        var changes = new List<Guid?>();
        var component = Desktop(Patients(), [row], changes);
        await InvokeAsync(component, "ToggleReviewSource", row.AppointmentId);
        SetParameter(component, "ReviewAppointmentId", row.AppointmentId);
        await InvokeAsync(component, "ToggleReviewSource", row.AppointmentId);
        await InvokeAsync(component, "ToggleReviewSource", Guid.NewGuid());
        Assert.Equal(new Guid?[] { row.AppointmentId, null }, changes);
    }

    [Fact]
    public async Task DesktopStatusFilterClearsHiddenHandoff()
    {
        var row = Row();
        var changes = new List<Guid?>();
        var component = Desktop(Patients(), [row], changes);
        SetParameter(component, "ReviewAppointmentId", row.AppointmentId);
        Field(component, "_status").SetValue(component, AppointmentStatus.Completed);
        await InvokeAsync(component, "ClearHiddenHandoff");
        await InvokeAsync(component, "ToggleReviewSource", row.AppointmentId);
        Assert.Null(Assert.Single(changes));
    }

    [Theory]
    [InlineData(typeof(JdcV17RescheduleDraft))]
    [InlineData(typeof(JdcV18LifecycleDraft))]
    public void HandoffPreselectsSecondSlotAndClearsPriorReview(Type type)
    {
        var rows = new[] { Row(), Row() with { StartUtc = Start.AddHours(1), EndUtc = Start.AddMinutes(90) } };
        var patients = Patients();
        var component = CreateDraft(type, patients, rows);
        Field(component, "selectedIndex").SetValue(component, 0);
        Invoke(component, "Review");
        Assert.NotNull(Field(component, "review").GetValue(component));
        Configure(component, patients, rows, Day, rows[1].AppointmentId);
        Assert.Equal(1, Selection(component));
        Assert.True(IsLinked(component));
        Assert.Null(Field(component, "review").GetValue(component));
    }

    [Theory]
    [InlineData(typeof(JdcV17RescheduleDraft))]
    [InlineData(typeof(JdcV18LifecycleDraft))]
    public void SameHandoffRetainsReviewUntilExplicitClear(Type type)
    {
        var row = Row();
        var rows = new[] { row };
        var patients = Patients();
        var component = CreateDraft(type, patients, rows, row.AppointmentId);
        Invoke(component, "Review");
        Configure(component, patients, rows, Day, row.AppointmentId);
        Assert.NotNull(Field(component, "review").GetValue(component));
        Configure(component, patients, rows, Day, null);
        AssertCleared(component);
    }

    [Theory]
    [InlineData(typeof(JdcV17RescheduleDraft))]
    [InlineData(typeof(JdcV18LifecycleDraft))]
    public void RefreshedReferenceCannotReplayExistingHandoff(Type type)
    {
        var row = Row();
        var rows = new[] { row };
        var patients = Patients();
        var component = CreateDraft(type, patients, rows, row.AppointmentId);
        Invoke(component, "Review");
        Configure(component, patients, rows.ToArray(), Day, row.AppointmentId);
        AssertCleared(component);
    }

    [Theory]
    [InlineData(typeof(JdcV17RescheduleDraft))]
    [InlineData(typeof(JdcV18LifecycleDraft))]
    public void HandoffCannotSelectSlotIneligibleForEitherReview(Type type)
    {
        var row = Row() with { EndUtc = Start.AddMinutes(15) };
        var component = CreateDraft(type, Patients(), [row], row.AppointmentId);
        AssertCleared(component);
    }

    [Theory]
    [InlineData(typeof(JdcV17RescheduleDraft))]
    [InlineData(typeof(JdcV18LifecycleDraft))]
    public void HandoffCannotSelectUnloadedAppointment(Type type)
    {
        var component = CreateDraft(type, Patients(), [Row()], Guid.NewGuid());
        AssertCleared(component);
    }

    private static JdcV14Appointments Desktop(PatientDetailsDto[] patients, AppointmentDto[] rows, List<Guid?> changes)
    {
        var component = new JdcV14Appointments();
        SetParameter(component, "OnReviewSelectionChanged", EventCallback.Factory.Create<Guid?>(new object(), changes.Add));
        Configure(component, patients, rows, Day, null);
        return component;
    }

    private static ComponentBase CreateDraft(Type type, PatientDetailsDto[] patients, AppointmentDto[] rows, Guid? id = null)
    {
        var component = (ComponentBase)Activator.CreateInstance(type)!;
        Configure(component, patients, rows, Day, id);
        return component;
    }

    private static void Configure(ComponentBase component, PatientDetailsDto[] patients, AppointmentDto[] rows, DateOnly day, Guid? id)
    {
        ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            ["Patients"] = patients,
            ["Appointments"] = rows,
            ["ClinicDate"] = day,
            ["ReviewAppointmentId"] = id
        }).SetParameterProperties(component);
        Invoke(component, "OnParametersSet");
    }

    private static void SetParameter(ComponentBase component, string name, object value) =>
        ParameterView.FromDictionary(new Dictionary<string, object?> { [name] = value }).SetParameterProperties(component);

    private static HashSet<Guid> ReviewableIds(ComponentBase component) => (HashSet<Guid>)Invoke(component, "ReviewableIds")!;
    private static Task InvokeAsync(ComponentBase component, string name, params object?[] args) => (Task)Invoke(component, name, args)!;
    private static object? Invoke(ComponentBase component, string name, params object?[] args) =>
        component.GetType().GetMethod(name, InstancePrivate)!.Invoke(component, args);

    private static FieldInfo Field(ComponentBase component, string name) => component.GetType().GetField(name, InstancePrivate)!;
    private static int Selection(ComponentBase component) => (int)Field(component, "selectedIndex").GetValue(component)!;

    private static bool IsLinked(ComponentBase component) =>
        (bool)component.GetType().GetProperty("LinkedSelectionActive", InstancePrivate)!.GetValue(component)!;

    private static void AssertCleared(ComponentBase component)
    {
        Assert.Equal(-1, Selection(component));
        Assert.False(IsLinked(component));
        Assert.Null(Field(component, "review").GetValue(component));
    }

    private static AppointmentDto Row() =>
        new(Guid.NewGuid(), PatientId, Guid.NewGuid(), null, 1, Start, Start.AddMinutes(30), AppointmentStatus.Scheduled, 1);

    private static PatientDetailsDto[] Patients() =>
        [new(PatientId, "DEMO-120", "Scoped Patient", null, null, string.Empty, true, 1, Start, Start)];
}
