using Janaki.Contracts;
using Janaki.Infrastructure.Time;
using Janaki.Modules.Appointments.Domain;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class AppointmentPolicyTests
{
    [Theory]
    [InlineData(ClinicRole.Receptionist, true)]
    [InlineData(ClinicRole.Administrator, true)]
    [InlineData(ClinicRole.Dentist, false)]
    [InlineData(ClinicRole.DentalAssistant, false)]
    [InlineData(ClinicRole.Owner, false)]
    public void UsesExistingReadAndWritePermissions(ClinicRole role, bool write)
    {
        var staff = Staff(role, write);
        Assert.True(AppointmentPolicy.CanRead(staff));
        Assert.Equal(write, AppointmentPolicy.CanWrite(staff));
        Assert.False(AppointmentPolicy.CanRead(staff with { IsActive = false }));
        Assert.False(AppointmentPolicy.CanWrite(staff with { IsActive = false }));
    }

    [Fact]
    public void MissingOrUnprivilegedAccountIsDenied()
    {
        Assert.False(AppointmentPolicy.CanRead(null));
        Assert.False(AppointmentPolicy.CanWrite(null));
        var staff = Staff(ClinicRole.Receptionist, true) with { Permissions = [] };
        Assert.False(AppointmentPolicy.CanRead(staff));
        Assert.False(AppointmentPolicy.CanWrite(staff));
    }

    [Fact]
    public void DentistWithoutSchedulingPermissionReadsOnlyOwnAppointments()
    {
        var staff = Staff(ClinicRole.Dentist, false);
        var record = Sample(staff.AccountId);
        Assert.Equal(staff.AccountId, AppointmentPolicy.DentistFilter(staff));
        Assert.True(AppointmentPolicy.CanReadRecord(staff, record));
        Assert.False(AppointmentPolicy.CanReadRecord(staff, record with { DentistAccountId = Guid.NewGuid() }));
    }

    [Fact]
    public void SchedulerCanReadAppointmentsOfOtherDentists()
    {
        var staff = Staff(ClinicRole.Receptionist, true);
        Assert.Null(AppointmentPolicy.DentistFilter(staff));
        Assert.True(AppointmentPolicy.CanReadRecord(staff, Sample(Guid.NewGuid())));
    }

    [Fact]
    public void OnlyActiveDentistsAreAssignable()
    {
        var dentist = Staff(ClinicRole.Dentist, false);
        Assert.True(AppointmentPolicy.IsAssignableDentist(dentist));
        Assert.False(AppointmentPolicy.IsAssignableDentist(dentist with { IsActive = false }));
        Assert.False(AppointmentPolicy.IsAssignableDentist(Staff(ClinicRole.Receptionist, true)));
        Assert.False(AppointmentPolicy.IsAssignableDentist(null));
    }

    [Fact]
    public void KathmanduDayUsesPreviousUtcEveningAndHalfOpenNextMidnight()
    {
        var range = ClinicDayRange.Calculate(new DateOnly(2026, 12, 24), new SystemClinicClock());
        Assert.Equal(new DateTimeOffset(2026, 12, 23, 18, 15, 0, TimeSpan.Zero), range.StartUtc);
        Assert.Equal(new DateTimeOffset(2026, 12, 24, 18, 15, 0, TimeSpan.Zero), range.EndUtc);
        Assert.Equal(TimeSpan.FromHours(24), range.EndUtc - range.StartUtc);
    }

    [Fact]
    public void InvalidDayBoundsAreRejected()
    {
        var clock = new SystemClinicClock();
        Assert.Throws<ArgumentException>(() => ClinicDayRange.Calculate(DateOnly.MinValue, clock));
        Assert.Throws<ArgumentException>(() => ClinicDayRange.Calculate(DateOnly.MaxValue, clock));
    }

    private static StaffAccountSummaryDto Staff(ClinicRole role, bool write) =>
        new(Guid.NewGuid(), "synthetic", "Test", true, [role], write
            ? [ClinicPermissions.AppointmentsRead, ClinicPermissions.AppointmentsWrite] : [ClinicPermissions.AppointmentsRead]);

    private static AppointmentRecord Sample(Guid dentist) =>
        new(Guid.NewGuid(), Guid.NewGuid(), dentist, null, 1, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(30),
            AppointmentStatus.Scheduled, 1);
}
