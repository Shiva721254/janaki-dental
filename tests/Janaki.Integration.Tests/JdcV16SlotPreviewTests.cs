using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV16SlotPreviewTests
{
    private static readonly DateOnly Day = new(2026, 12, 27);
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 4, 15, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(600, 1, AppointmentStatus.Scheduled, JdcV16SlotReview.VisibleConflict)]
    [InlineData(570, 1, AppointmentStatus.Scheduled, JdcV16SlotReview.NoVisibleConflict)]
    [InlineData(630, 1, AppointmentStatus.Scheduled, JdcV16SlotReview.NoVisibleConflict)]
    [InlineData(600, 2, AppointmentStatus.Scheduled, JdcV16SlotReview.NoVisibleConflict)]
    [InlineData(600, 1, AppointmentStatus.Cancelled, JdcV16SlotReview.NoVisibleConflict)]
    [InlineData(600, 1, AppointmentStatus.Completed, JdcV16SlotReview.VisibleConflict)]
    [InlineData(600, 1, AppointmentStatus.NoShow, JdcV16SlotReview.NoVisibleConflict)]
    public void ReviewsVisibleSnapshotWithHalfOpenIntervals(int minute, int chair, string status, JdcV16SlotReview expected)
    {
        var patient = Patient(true);
        var row = Appointment(patient.PatientId, status);
        Assert.Equal(expected, JdcV16SlotPreview.Review(Day, chair, minute, [patient], [row]));
    }

    [Theory]
    [InlineData(0, 600)]
    [InlineData(4, 600)]
    [InlineData(1, 601)]
    [InlineData(1, 510)]
    [InlineData(1, 990)]
    public void RejectsUnsupportedSyntheticSlot(int chair, int minute) =>
        Assert.Equal(JdcV16SlotReview.InvalidDraft, JdcV16SlotPreview.Review(Day, chair, minute, [Patient(true)], []));

    [Fact]
    public void RequiresExactlyOneActiveScopedPatient()
    {
        Assert.Equal(JdcV16SlotReview.ActivePatientRequired, JdcV16SlotPreview.Review(Day, 1, 600, [], []));
        Assert.Equal(JdcV16SlotReview.ActivePatientRequired, JdcV16SlotPreview.Review(Day, 1, 600, [Patient(false)], []));
        Assert.Equal(JdcV16SlotReview.ActivePatientRequired, JdcV16SlotPreview.Review(Day, 1, 600, [Patient(true) with { PatientId = Guid.Empty }], []));
        Assert.Equal(JdcV16SlotReview.ActivePatientRequired, JdcV16SlotPreview.Review(Day, 1, 600, [Patient(true), Patient(true)], []));
    }

    [Fact]
    public void DoesNotTreatPreviousDayAsAConflict()
    {
        var patient = Patient(true);
        var row = Appointment(patient.PatientId, AppointmentStatus.Scheduled);
        Assert.Equal(JdcV16SlotReview.NoVisibleConflict, JdcV16SlotPreview.Review(Day.AddDays(1), 1, 600, [patient], [row]));
    }

    private static PatientDetailsDto Patient(bool isActive) => new(Guid.NewGuid(), "SYN-001", "Synthetic patient", null,
        null, string.Empty, isActive, 1, Start, Start);

    private static AppointmentDto Appointment(Guid patientId, string status) => new(Guid.NewGuid(), patientId, Guid.NewGuid(), null,
        1, Start, Start.AddMinutes(30), status, 1);
}
