using Janaki.Contracts;
using Janaki.Modules.Appointments.Domain;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class AppointmentDomainTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 24, 10, 0, 0, TimeSpan.FromMinutes(345));

    [Fact]
    public void CreatesScheduledVersionOneInUtc()
    {
        var request = Sample();
        var result = AppointmentAggregate.Create(request).Record;
        Assert.Equal(request.AppointmentId, result.AppointmentId);
        Assert.Equal(request.PatientId, result.PatientId);
        Assert.Equal(AppointmentStatus.Scheduled, result.Status);
        Assert.Equal(1L, result.RowVersion);
        Assert.Equal(TimeSpan.Zero, result.StartUtc.Offset);
        Assert.Equal(Start.ToUniversalTime(), result.StartUtc);
    }

    [Fact]
    public void AcceptsOptionalTreatment()
    {
        var result = AppointmentAggregate.Create(Sample()).Record;
        Assert.Null(result.TreatmentId);
        var request = Sample();
        Assert.NotNull(AppointmentAggregate.Create(request with { Slot = request.Slot with { TreatmentId = Guid.NewGuid() } }).Record.TreatmentId);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void RejectsNonPositiveChair(int chair)
    {
        var request = Sample();
        Assert.Throws<ArgumentException>(() => AppointmentAggregate.Create(request with { Slot = request.Slot with { ChairNumber = chair } }));
    }

    [Fact]
    public void RejectsEmptyIdentities()
    {
        var request = Sample();
        Assert.Throws<ArgumentException>(() => AppointmentAggregate.Create(request with { AppointmentId = Guid.Empty }));
        Assert.Throws<ArgumentException>(() => AppointmentAggregate.Create(request with { PatientId = Guid.Empty }));
        Assert.Throws<ArgumentException>(() => AppointmentAggregate.Create(request with { Slot = request.Slot with { DentistAccountId = Guid.Empty } }));
        Assert.Throws<ArgumentException>(() => AppointmentAggregate.Create(request with { Slot = request.Slot with { TreatmentId = Guid.Empty } }));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void RejectsInvalidIntervals(int minutes)
    {
        var request = Sample();
        Assert.Throws<ArgumentException>(() => AppointmentAggregate.Create(request with { Slot = request.Slot with { EndUtc = Start.AddMinutes(minutes) } }));
    }

    [Fact]
    public void RejectsSubMicrosecondInstantsRatherThanSilentlyChangingInterval()
    {
        var request = Sample();
        Assert.Throws<ArgumentException>(() => AppointmentAggregate.Create(request with { Slot = request.Slot with { StartUtc = Start.AddTicks(1) } }));
    }

    [Fact]
    public void ReschedulingPreservesIdentityAndIncrementsVersion()
    {
        var original = AppointmentAggregate.Create(Sample());
        var next = original.Reschedule(new(1, Sample().Slot with { ChairNumber = 2 }))!;
        Assert.Equal(original.Record.AppointmentId, next.Record.AppointmentId);
        Assert.Equal(original.Record.PatientId, next.Record.PatientId);
        Assert.Equal(2, next.Record.ChairNumber);
        Assert.Equal(2L, next.Record.RowVersion);
        Assert.Equal(AppointmentStatus.Scheduled, next.Record.Status);
    }

    [Fact]
    public void RefusesStaleVersionsAndOverflow()
    {
        var appointment = AppointmentAggregate.Create(Sample());
        Assert.Null(appointment.Reschedule(new(2, Sample().Slot)));
        Assert.Null(appointment.ChangeStatus(new(2, AppointmentStatus.Cancelled), Start));
        var overflow = new AppointmentAggregate(appointment.Record with { RowVersion = long.MaxValue });
        Assert.Null(overflow.Reschedule(new(long.MaxValue, Sample().Slot)));
        Assert.Null(overflow.ChangeStatus(new(long.MaxValue, AppointmentStatus.Cancelled), Start));
    }

    [Theory]
    [InlineData(AppointmentStatus.Completed)]
    [InlineData(AppointmentStatus.Cancelled)]
    [InlineData(AppointmentStatus.NoShow)]
    public void TerminalTransitionsKeepHistoryAndCannotBeReversed(string status)
    {
        var appointment = AppointmentAggregate.Create(Sample());
        var terminal = appointment.ChangeStatus(new(1, status), Start)!;
        Assert.Equal(appointment.Record.AppointmentId, terminal.Record.AppointmentId);
        Assert.Equal(status, terminal.Record.Status);
        Assert.Equal(2L, terminal.Record.RowVersion);
        Assert.Null(terminal.Reschedule(new(2, Sample().Slot)));
        Assert.Null(terminal.ChangeStatus(new(2, AppointmentStatus.Cancelled), Start));
    }

    [Theory]
    [InlineData(AppointmentStatus.Completed)]
    [InlineData(AppointmentStatus.NoShow)]
    public void CannotCompleteOrMarkNoShowBeforeStart(string status)
    {
        var appointment = AppointmentAggregate.Create(Sample());
        Assert.Null(appointment.ChangeStatus(new(1, status), Start.AddTicks(-1)));
    }

    [Theory]
    [InlineData("scheduled")]
    [InlineData("CANCELLED")]
    [InlineData("unknown")]
    [InlineData(null)]
    public void RejectsUnknownOrNonTerminalStatus(string? status)
    {
        var appointment = AppointmentAggregate.Create(Sample());
        Assert.Throws<ArgumentException>(() => appointment.ChangeStatus(new(1, status!), Start));
    }

    private static CreateAppointmentRequest Sample() =>
        new(Guid.NewGuid(), Guid.NewGuid(), new(Guid.NewGuid(), null, 1, Start, Start.AddMinutes(30)));
}
