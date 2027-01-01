using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV18LifecycleTests
{
    private static readonly DateOnly Day = new(2026, 12, 27);
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 4, 15, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(AppointmentStatus.Cancelled, "before", JdcV18LifecycleOutcome.ReviewOnly)]
    [InlineData(AppointmentStatus.Cancelled, "at-start", JdcV18LifecycleOutcome.ReviewOnly)]
    [InlineData(AppointmentStatus.Completed, "before", JdcV18LifecycleOutcome.TooEarly)]
    [InlineData(AppointmentStatus.Completed, "at-start", JdcV18LifecycleOutcome.ReviewOnly)]
    [InlineData(AppointmentStatus.NoShow, "before", JdcV18LifecycleOutcome.TooEarly)]
    [InlineData(AppointmentStatus.NoShow, "at-start", JdcV18LifecycleOutcome.ReviewOnly)]
    [InlineData(AppointmentStatus.Scheduled, "before", JdcV18LifecycleOutcome.InvalidScenario)]
    [InlineData(AppointmentStatus.Cancelled, "unknown", JdcV18LifecycleOutcome.InvalidScenario)]
    public void ReviewsWithoutChangingStatus(string target, string scenario, JdcV18LifecycleOutcome expected)
    {
        var patient = Patient(true);
        var row = Appointment(patient.PatientId);
        Assert.Equal(expected, JdcV18LifecyclePreview.Review(Day, row.AppointmentId, target, scenario, [patient], [row]));
        Assert.Equal(AppointmentStatus.Scheduled, row.Status);
        Assert.Equal(1L, row.RowVersion);
    }

    [Fact]
    public void RejectsWrongScopeAndDuplicateIdentity()
    {
        var patient = Patient(true);
        var row = Appointment(patient.PatientId);
        Assert.Empty(JdcV18LifecyclePreview.Eligible(Day, [], [row]));
        Assert.Empty(JdcV18LifecyclePreview.Eligible(Day, [patient with { IsActive = false }], [row]));
        Assert.Empty(JdcV18LifecyclePreview.Eligible(Day, [patient, Patient(true)], [row]));
        Assert.Empty(JdcV18LifecyclePreview.Eligible(Day, [Patient(true)], [row]));
        Assert.Empty(JdcV18LifecyclePreview.Eligible(Day, [patient], [row, row]));
        Assert.Empty(JdcV18LifecyclePreview.Eligible(Day.AddDays(1), [patient], [row]));
    }

    [Theory]
    [InlineData(AppointmentStatus.Cancelled, 1L)]
    [InlineData(AppointmentStatus.Completed, 1L)]
    [InlineData(AppointmentStatus.NoShow, 1L)]
    [InlineData(AppointmentStatus.Scheduled, 0L)]
    [InlineData(AppointmentStatus.Scheduled, long.MaxValue)]
    public void RejectsTerminalAndInvalidVersion(string status, long version)
    {
        var patient = Patient(true);
        var row = Appointment(patient.PatientId) with { Status = status, RowVersion = version };
        Assert.Empty(JdcV18LifecyclePreview.Eligible(Day, [patient], [row]));
        Assert.Equal(JdcV18LifecycleOutcome.IneligibleAppointment, JdcV18LifecyclePreview.Review(Day, row.AppointmentId,
            AppointmentStatus.Cancelled, "before", [patient], [row]));
    }

    private static PatientDetailsDto Patient(bool isActive) => new(Guid.NewGuid(), "SYN-001", "Synthetic patient", null,
        null, string.Empty, isActive, 1, Start, Start);

    private static AppointmentDto Appointment(Guid patientId) =>
        new(Guid.NewGuid(), patientId, Guid.NewGuid(), null, 1, Start, Start.AddMinutes(30), AppointmentStatus.Scheduled, 1);
}
