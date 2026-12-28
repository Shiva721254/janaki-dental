using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV17RescheduleTests
{
    private static readonly DateOnly Day = new(2026, 12, 27);
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 4, 15, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(600, 1, JdcV17RescheduleOutcome.UnchangedSlot)]
    [InlineData(630, 1, JdcV17RescheduleOutcome.NoVisibleConflict)]
    [InlineData(600, 2, JdcV17RescheduleOutcome.NoVisibleConflict)]
    [InlineData(720, 1, JdcV17RescheduleOutcome.VisibleConflict)]
    [InlineData(660, 2, JdcV17RescheduleOutcome.NoVisibleConflict)]
    [InlineData(600, 4, JdcV17RescheduleOutcome.InvalidDraft)]
    public void ReviewsProposedSlotWithoutMutatingOriginal(int minute, int chair, JdcV17RescheduleOutcome outcome)
    {
        var patient = Patient(true);
        var original = Appointment(patient.PatientId, AppointmentStatus.Scheduled, 1, 0);
        var completed = Appointment(Guid.NewGuid(), AppointmentStatus.Completed, 1, 120);
        var cancelled = Appointment(Guid.NewGuid(), AppointmentStatus.Cancelled, 2, 60);
        var rows = new[] { original, completed, cancelled };
        Assert.Equal(outcome, JdcV17ReschedulePreview.Review(Day, chair, minute, original.AppointmentId, [patient], rows));
        Assert.Equal(original, rows[0]);
    }

    [Theory]
    [InlineData(AppointmentStatus.Cancelled)]
    [InlineData(AppointmentStatus.Completed)]
    [InlineData(AppointmentStatus.NoShow)]
    public void RejectsTerminalAppointment(string status)
    {
        var patient = Patient(true);
        var row = Appointment(patient.PatientId, status, 1, 0);
        Assert.Empty(JdcV17ReschedulePreview.Eligible(Day, [patient], [row]));
        Assert.Equal(JdcV17RescheduleOutcome.IneligibleAppointment, JdcV17ReschedulePreview.Review(Day, 2, 600, row.AppointmentId, [patient], [row]));
    }

    [Fact]
    public void EligibilityExcludesOutsideScopeWrongDayAndUnsupportedDuration()
    {
        var patient = Patient(true);
        var original = Appointment(patient.PatientId, AppointmentStatus.Scheduled, 1, 0);
        var other = Appointment(Guid.NewGuid(), AppointmentStatus.Scheduled, 2, 0);
        var tomorrow = Appointment(patient.PatientId, AppointmentStatus.Scheduled, 3, 1440);
        var longRow = Appointment(patient.PatientId, AppointmentStatus.Scheduled, 2, 60) with { EndUtc = Start.AddMinutes(120) };
        Assert.Equal(original, Assert.Single(JdcV17ReschedulePreview.Eligible(Day, [patient], [original, other, tomorrow, longRow])));
    }

    [Fact]
    public void DuplicateIdentityIsNotEligible()
    {
        var patient = Patient(true);
        var row = Appointment(patient.PatientId, AppointmentStatus.Scheduled, 1, 0);
        Assert.Empty(JdcV17ReschedulePreview.Eligible(Day, [patient], [row, row with { ChairNumber = 2 }]));
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(long.MaxValue)]
    public void InvalidOrExhaustedRowVersionIsNotEligible(long version)
    {
        var patient = Patient(true);
        var row = Appointment(patient.PatientId, AppointmentStatus.Scheduled, 1, 0) with { RowVersion = version };
        Assert.Empty(JdcV17ReschedulePreview.Eligible(Day, [patient], [row]));
    }

    [Fact]
    public void ActivePatientScopeIsRequired()
    {
        var inactive = Patient(false);
        var row = Appointment(inactive.PatientId, AppointmentStatus.Scheduled, 1, 0);
        Assert.Empty(JdcV17ReschedulePreview.Eligible(Day, [inactive], [row]));
        Assert.Empty(JdcV17ReschedulePreview.Eligible(Day, [], [row]));
        Assert.Empty(JdcV17ReschedulePreview.Eligible(Day, [Patient(true), inactive], [row]));
    }

    [Fact]
    public void UnchangedSlotStillDetectsASecondChairBlockingAppointment()
    {
        var patient = Patient(true);
        var row = Appointment(patient.PatientId, AppointmentStatus.Scheduled, 1, 0);
        var duplicateSlot = Appointment(Guid.NewGuid(), AppointmentStatus.Scheduled, 1, 0);
        Assert.Equal(JdcV17RescheduleOutcome.VisibleConflict, JdcV17ReschedulePreview.Review(Day, 1, 600, row.AppointmentId, [patient], [row, duplicateSlot]));
    }

    private static PatientDetailsDto Patient(bool isActive) => new(Guid.NewGuid(), "SYN-001", "Synthetic patient", null,
        null, string.Empty, isActive, 1, Start, Start);

    private static AppointmentDto Appointment(Guid patientId, string status, int chair, int minute) =>
        new(Guid.NewGuid(), patientId, Guid.NewGuid(), null, chair, Start.AddMinutes(minute), Start.AddMinutes(minute + 30), status, 1);
}
