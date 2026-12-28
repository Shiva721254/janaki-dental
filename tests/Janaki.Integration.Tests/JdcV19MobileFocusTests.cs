using System.Reflection;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV19MobileFocusTests
{
    private static readonly DateOnly Day = new(2026, 12, 27);
    private static readonly DateTimeOffset Start = new(2026, 12, 26, 18, 15, 0, TimeSpan.Zero);
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public void SameSnapshotRerenderPreservesSelectedSlotAndPendingFocus()
    {
        var rows = Rows();
        var agenda = Agenda(rows);
        Call(agenda, "ToggleSelection", rows[0].AppointmentId);
        Call(agenda, "MoveSelection", 1);
        Assert.Equal("Next", PendingFocus(agenda));
        Load(agenda, rows, agenda.Patients, Day);
        Assert.Equal(1, Index(agenda, rows));
        Assert.Equal("Next", PendingFocus(agenda));
    }

    [Fact]
    public void NewAppointmentSnapshotClearsSelectionAndScheduledFocus()
    {
        var rows = Rows();
        var agenda = Agenda(rows);
        Call(agenda, "ToggleSelection", rows[0].AppointmentId);
        Call(agenda, "MoveSelection", 1);
        Load(agenda, rows.ToArray(), agenda.Patients, Day);
        Assert.Equal(-1, Index(agenda, rows));
        Assert.Equal("None", PendingFocus(agenda));
    }

    [Fact]
    public void SameIdMutationClearsSelectionAndScheduledFocus()
    {
        var rows = Rows();
        var agenda = Agenda(rows);
        Call(agenda, "ToggleSelection", rows[0].AppointmentId);
        Call(agenda, "MoveSelection", 1);
        rows[1] = rows[1] with { RowVersion = 2 };
        Load(agenda, rows, agenda.Patients, Day);
        Assert.Equal(-1, Index(agenda, rows));
        Assert.Equal("None", PendingFocus(agenda));
    }

    [Fact]
    public void NewPatientSnapshotClearsSelectionAndScheduledFocus()
    {
        var rows = Rows();
        var agenda = Agenda(rows);
        Call(agenda, "ToggleSelection", rows[0].AppointmentId);
        Call(agenda, "MoveSelection", 1);
        Load(agenda, rows, [Patient()], Day);
        Assert.Equal(-1, Index(agenda, rows));
        Assert.Equal("None", PendingFocus(agenda));
    }

    [Theory]
    [InlineData(0, 1, 1, "Next")]
    [InlineData(1, 1, 2, "Next")]
    [InlineData(2, 1, 3, "Detail")]
    [InlineData(3, -1, 2, "Previous")]
    [InlineData(2, -1, 1, "Previous")]
    [InlineData(1, -1, 0, "Detail")]
    [InlineData(0, -1, 0, "None")]
    [InlineData(3, 1, 3, "None")]
    [InlineData(1, 2, 1, "None")]
    public void SelectsFocusTargetOnlyForSuccessfulVisibleMoves(int start, int direction, int target, string focus)
    {
        var rows = Rows();
        var agenda = Agenda(rows);
        Call(agenda, "ToggleSelection", rows[start].AppointmentId);
        Call(agenda, "MoveSelection", direction);
        Assert.Equal(target, Index(agenda, rows));
        Assert.Equal(focus, PendingFocus(agenda));
    }

    [Fact]
    public void ResetAndDateChangeCancelScheduledFocus()
    {
        var rows = Rows();
        var agenda = Agenda(rows);
        Call(agenda, "ToggleSelection", rows[0].AppointmentId);
        Call(agenda, "MoveSelection", 1);
        Call(agenda, "ResetFilters");
        Assert.Equal("None", PendingFocus(agenda));
        Call(agenda, "ToggleSelection", rows[0].AppointmentId);
        Call(agenda, "MoveSelection", 1);
        Load(agenda, rows, agenda.Patients, Day.AddDays(1));
        Assert.Equal("None", PendingFocus(agenda));
    }

    private static AppointmentDto[] Rows() => [Row(1, 60), Row(2, 120), Row(1, 180), Row(3, 240)];

    private static AppointmentDto Row(int chair, int minute) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, chair, Start.AddMinutes(minute),
            Start.AddMinutes(minute + 30), AppointmentStatus.Scheduled, 1);

    private static PatientDetailsDto Patient() =>
        new(Guid.NewGuid(), "SYN-019", "Synthetic patient", null, null, string.Empty, true, 1, Start, Start);

    private static JdcV14MobileAgenda Agenda(AppointmentDto[] rows)
    {
        var agenda = new JdcV14MobileAgenda();
        Load(agenda, rows, [], Day);
        return agenda;
    }

    private static void Load(JdcV14MobileAgenda agenda, AppointmentDto[] rows, IReadOnlyList<PatientDetailsDto> patients, DateOnly day)
    {
        var parameters = new Dictionary<string, object?> { ["Appointments"] = rows, ["Patients"] = patients, ["ClinicDate"] = day };
        ParameterView.FromDictionary(parameters).SetParameterProperties(agenda);
        Call(agenda, "OnParametersSet");
    }

    private static object? Call(JdcV14MobileAgenda agenda, string name, params object[] arguments) =>
        typeof(JdcV14MobileAgenda).GetMethod(name, PrivateInstance)!.Invoke(agenda, arguments);

    private static int Index(JdcV14MobileAgenda agenda, AppointmentDto[] rows) => (int)Call(agenda, "SelectionIndex", (object)rows)!;

    private static string PendingFocus(JdcV14MobileAgenda agenda) =>
        typeof(JdcV14MobileAgenda).GetField("pendingFocus", PrivateInstance)!.GetValue(agenda)!.ToString()!;
}
