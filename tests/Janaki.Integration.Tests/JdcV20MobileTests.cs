using System.Reflection;
using System.Text.RegularExpressions;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV20MobileTests
{
    private static readonly DateOnly Day = new(2026, 12, 27);
    private static readonly DateTimeOffset Start = new(2026, 12, 26, 18, 15, 0, TimeSpan.Zero);
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public void DefaultAgendaRetainsAllLoadedAppointments()
    {
        var (patients, rows) = Scenario();
        var agenda = Agenda(rows, patients);
        Assert.False(IsScoped(agenda));
        Assert.Equal(rows, Visible(agenda, rows));
    }

    [Fact]
    public void PatientScopeIntersectsChairAndStatusWithoutChangingSource()
    {
        var (patients, rows) = Scenario();
        var agenda = Agenda(rows, patients);
        Call(agenda, "SetRetrievedPatientOnly", true);
        Assert.Equal(new[] { rows[0], rows[2], rows[3] }, Visible(agenda, rows));
        SetField(agenda, "selectedChair", 2);
        Assert.Equal(new[] { rows[2], rows[3] }, Visible(agenda, rows));
        SetField(agenda, "selectedStatus", AppointmentStatus.Scheduled);
        Assert.Equal(rows[3], Assert.Single(Visible(agenda, rows)));
        Assert.Equal(5, agenda.Appointments.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ScopeChangeCancelsSelectionAndPendingFocus(bool enabled)
    {
        var (patients, rows) = Scenario();
        var agenda = Agenda(rows, patients);
        Call(agenda, "SetRetrievedPatientOnly", !enabled);
        Call(agenda, "ToggleSelection", rows[0].AppointmentId);
        Call(agenda, "MoveSelection", 1);
        Assert.NotEqual("None", PendingFocus(agenda));
        Call(agenda, "SetRetrievedPatientOnly", enabled);
        Assert.Equal(enabled, IsScoped(agenda));
        AssertCleared(agenda, rows);
    }

    [Fact]
    public void SameSnapshotRetainsOptInAndNavigationFocus()
    {
        var (patients, rows) = Scenario();
        var agenda = Agenda(rows, patients);
        Call(agenda, "SetRetrievedPatientOnly", true);
        Call(agenda, "ToggleSelection", rows[0].AppointmentId);
        Call(agenda, "MoveSelection", 1);
        Load(agenda, rows, patients, Day);
        Assert.True(IsScoped(agenda));
        Assert.Equal(2, Index(agenda, rows));
        Assert.Equal("Next", PendingFocus(agenda));
    }

    [Theory]
    [InlineData("date")]
    [InlineData("appointments")]
    [InlineData("patients")]
    public void NewSnapshotOrDateClearsPatientScope(string change)
    {
        var (patients, rows) = Scenario();
        var agenda = Agenda(rows, patients);
        Call(agenda, "SetRetrievedPatientOnly", true);
        Call(agenda, "ToggleSelection", rows[0].AppointmentId);
        Call(agenda, "MoveSelection", 1);
        Refresh(agenda, rows, patients, change);
        Assert.False(IsScoped(agenda));
        AssertCleared(agenda, rows);
    }

    [Fact]
    public void ResetRestoresAllLoadedSlots()
    {
        var (patients, rows) = Scenario();
        var agenda = Agenda(rows, patients);
        Call(agenda, "SetRetrievedPatientOnly", true);
        SetField(agenda, "selectedChair", 2);
        SetField(agenda, "selectedStatus", AppointmentStatus.Scheduled);
        Call(agenda, "ResetFilters");
        Assert.False(IsScoped(agenda));
        Assert.Equal(rows, Visible(agenda, rows));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(-1)]
    public async Task MissingAmbiguousOrEmptyPatientScopeCannotBeEnabled(int patientCount)
    {
        var (_, rows) = Scenario();
        var patients = Scope(patientCount);
        var agenda = Agenda(rows, patients);
        Call(agenda, "SetRetrievedPatientOnly", true);
        Assert.False(IsScoped(agenda));
        Assert.Equal(rows, Visible(agenda, rows));
        var html = await RenderAgenda(rows, patients);
        Assert.DoesNotContain("jdc-v20-agenda-patient-only", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RetrievedPatientCheckboxIsOptInAndDoesNotExposeIdentifiers()
    {
        var (patients, rows) = Scenario();
        var html = await RenderAgenda(rows, patients);
        var checkbox = Regex.Match(html, "<input\\b[^>]*id=\"jdc-v20-agenda-patient-only\"[^>]*>").Value;
        Assert.NotEmpty(checkbox);
        Assert.Contains("type=\"checkbox\"", checkbox, StringComparison.Ordinal);
        Assert.DoesNotContain("checked", checkbox, StringComparison.Ordinal);
        Assert.Contains("Show retrieved patient only", html, StringComparison.Ordinal);
        Assert.Contains("5 of 5 appointments shown.", html, StringComparison.Ordinal);
        AssertNoIdentifiers(html, patients[0], rows);
    }

    [Fact]
    public void MutatedPatientListIdentityInvalidatesOptInAndSelection()
    {
        var (patients, rows) = Scenario();
        var agenda = Agenda(rows, patients);
        Call(agenda, "SetRetrievedPatientOnly", true);
        Call(agenda, "ToggleSelection", rows[0].AppointmentId);
        patients[0] = Patient();
        Load(agenda, rows, patients, Day);
        Assert.False(IsScoped(agenda));
        AssertCleared(agenda, rows);
    }

    private static void AssertNoIdentifiers(string html, PatientDetailsDto patient, AppointmentDto[] rows)
    {
        Assert.Contains(patient.FullName, html, StringComparison.Ordinal);
        Assert.Contains("Patient details unavailable", html, StringComparison.Ordinal);
        Assert.DoesNotContain(patient.PatientId.ToString(), html, StringComparison.Ordinal);
        foreach (var row in rows)
        {
            Assert.DoesNotContain(row.AppointmentId.ToString(), html, StringComparison.Ordinal);
            Assert.DoesNotContain(row.PatientId.ToString(), html, StringComparison.Ordinal);
        }
    }

    private static void AssertCleared(JdcV14MobileAgenda agenda, AppointmentDto[] rows)
    {
        Assert.Equal(-1, Index(agenda, rows));
        Assert.Equal("None", PendingFocus(agenda));
    }

    private static (PatientDetailsDto[] Patients, AppointmentDto[] Rows) Scenario()
    {
        var known = Patient();
        var other = Guid.NewGuid();
        return ([known], [Row(known.PatientId, 1, 60), Row(other, 1, 120),
            Row(known.PatientId, 2, 180, AppointmentStatus.Completed), Row(known.PatientId, 2, 240), Row(other, 2, 300)]);
    }

    private static PatientDetailsDto[] Scope(int count) => count switch
    {
        0 => [],
        2 => [Patient(), Patient()],
        -1 => [Patient() with { PatientId = Guid.Empty }],
        _ => throw new ArgumentOutOfRangeException(nameof(count))
    };

    private static AppointmentDto Row(Guid patientId, int chair, int minute, string status = AppointmentStatus.Scheduled) =>
        new(Guid.NewGuid(), patientId, Guid.NewGuid(), null, chair, Start.AddMinutes(minute),
            Start.AddMinutes(minute + 30), status, 1);

    private static PatientDetailsDto Patient() =>
        new(Guid.NewGuid(), "SYN-020", "Synthetic retrieved patient", null, null, string.Empty, true, 1, Start, Start);

    private static JdcV14MobileAgenda Agenda(AppointmentDto[] rows, PatientDetailsDto[] patients)
    {
        var agenda = new JdcV14MobileAgenda();
        Load(agenda, rows, patients, Day);
        return agenda;
    }

    private static void Refresh(JdcV14MobileAgenda agenda, AppointmentDto[] rows, PatientDetailsDto[] patients, string change) =>
        Load(agenda, change == "appointments" ? rows.ToArray() : rows,
            change == "patients" ? patients.ToArray() : patients, change == "date" ? Day.AddDays(1) : Day);

    private static void Load(JdcV14MobileAgenda agenda, AppointmentDto[] rows, PatientDetailsDto[] patients, DateOnly day)
    {
        ParameterView.FromDictionary(Parameters(rows, patients, day)).SetParameterProperties(agenda);
        Call(agenda, "OnParametersSet");
    }

    private static object? Call(JdcV14MobileAgenda agenda, string name, params object[] arguments) =>
        typeof(JdcV14MobileAgenda).GetMethod(name, PrivateInstance)!.Invoke(agenda, arguments);

    private static void SetField(JdcV14MobileAgenda agenda, string name, object value) =>
        typeof(JdcV14MobileAgenda).GetField(name, PrivateInstance)!.SetValue(agenda, value);

    private static bool IsScoped(JdcV14MobileAgenda agenda) =>
        (bool)typeof(JdcV14MobileAgenda).GetField("retrievedPatientOnly", PrivateInstance)!.GetValue(agenda)!;

    private static AppointmentDto[] Visible(JdcV14MobileAgenda agenda, AppointmentDto[] rows) =>
        (AppointmentDto[])Call(agenda, "VisibleRows", (object)rows)!;

    private static int Index(JdcV14MobileAgenda agenda, AppointmentDto[] rows) =>
        (int)Call(agenda, "SelectionIndex", (object)rows)!;

    private static string PendingFocus(JdcV14MobileAgenda agenda) =>
        typeof(JdcV14MobileAgenda).GetField("pendingFocus", PrivateInstance)!.GetValue(agenda)!.ToString()!;

    private static Dictionary<string, object?> Parameters(AppointmentDto[] rows, PatientDetailsDto[] patients, DateOnly day) => new()
    {
        ["Appointments"] = rows,
        ["Patients"] = patients,
        ["ClinicDate"] = day
    };

    private static async Task<string> RenderAgenda(AppointmentDto[] rows, PatientDetailsDto[] patients)
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var result = await renderer.RenderComponentAsync<JdcV14MobileAgenda>(ParameterView.FromDictionary(Parameters(rows, patients, Day)));
            return result.ToHtmlString();
        });
    }
}
