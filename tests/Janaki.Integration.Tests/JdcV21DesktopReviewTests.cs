using System.Reflection;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV21DesktopReviewTests
{
    private static readonly DateOnly Day = new(2026, 12, 27);
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 4, 15, 0, TimeSpan.Zero);
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public void IncomingEligibleMobileLinkRevealsFilteredDesktopRow()
    {
        var patient = Patient();
        var row = Row(patient.PatientId);
        var desktop = Desktop(patient, row);
        Status(desktop).SetValue(desktop, AppointmentStatus.Completed);
        SetLink(desktop, row.AppointmentId);
        Assert.Equal(string.Empty, Status(desktop).GetValue(desktop));
        Assert.Equal(row, Assert.Single(Visible(desktop)));
    }

    [Fact]
    public void IneligibleIncomingLinkDoesNotResetDesktopFilter()
    {
        var patient = Patient();
        var row = Row(patient.PatientId);
        var desktop = Desktop(patient, row);
        Status(desktop).SetValue(desktop, AppointmentStatus.Completed);
        SetLink(desktop, Guid.NewGuid());
        Assert.Equal(AppointmentStatus.Completed, Status(desktop).GetValue(desktop));
        Assert.Empty(Visible(desktop));
    }

    private static JdcV14Appointments Desktop(PatientDetailsDto patient, AppointmentDto row)
    {
        var desktop = new JdcV14Appointments();
        ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            ["Patients"] = new[] { patient },
            ["Appointments"] = new[] { row },
            ["ClinicDate"] = Day
        }).SetParameterProperties(desktop);
        Apply(desktop);
        return desktop;
    }

    private static void SetLink(JdcV14Appointments desktop, Guid id)
    {
        ParameterView.FromDictionary(new Dictionary<string, object?> { ["ReviewAppointmentId"] = id }).SetParameterProperties(desktop);
        Apply(desktop);
    }

    private static void Apply(JdcV14Appointments desktop) =>
        typeof(JdcV14Appointments).GetMethod("OnParametersSet", PrivateInstance)!.Invoke(desktop, null);

    private static FieldInfo Status(JdcV14Appointments desktop) => desktop.GetType().GetField("_status", PrivateInstance)!;

    private static AppointmentDto[] Visible(JdcV14Appointments desktop) =>
        (AppointmentDto[])desktop.GetType().GetMethod("VisibleAppointments", PrivateInstance)!.Invoke(desktop, null)!;

    private static PatientDetailsDto Patient() =>
        new(Guid.NewGuid(), "SYN-021", "Synthetic patient", null, null, string.Empty, true, 1, Start, Start);

    private static AppointmentDto Row(Guid patient) =>
        new(Guid.NewGuid(), patient, Guid.NewGuid(), null, 1, Start, Start.AddMinutes(30), AppointmentStatus.Scheduled, 1);
}
