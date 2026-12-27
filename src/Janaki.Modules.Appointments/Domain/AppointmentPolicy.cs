using Janaki.Contracts;

namespace Janaki.Modules.Appointments.Domain;

internal static class AppointmentPolicy
{
    internal static bool CanRead(StaffAccountSummaryDto? staff) =>
        staff is { IsActive: true } && staff.Permissions.Contains(ClinicPermissions.AppointmentsRead, StringComparer.Ordinal);

    internal static bool CanWrite(StaffAccountSummaryDto? staff) =>
        CanRead(staff) && staff!.Permissions.Contains(ClinicPermissions.AppointmentsWrite, StringComparer.Ordinal);

    internal static Guid? DentistFilter(StaffAccountSummaryDto staff) =>
        staff.Roles.Contains(ClinicRole.Dentist) && !CanWrite(staff) ? staff.AccountId : null;

    internal static bool CanReadRecord(StaffAccountSummaryDto? staff, AppointmentRecord record) =>
        CanRead(staff) && (DentistFilter(staff!) is not Guid dentist || dentist == record.DentistAccountId);

    internal static bool IsAssignableDentist(StaffAccountSummaryDto? staff) =>
        staff is { IsActive: true } && staff.Roles.Contains(ClinicRole.Dentist);
}

internal static class ClinicDayRange
{
    internal static (DateTimeOffset StartUtc, DateTimeOffset EndUtc) Calculate(DateOnly date, IClinicClock clock)
    {
        if (date == DateOnly.MinValue || date == DateOnly.MaxValue) throw new ArgumentException("invalid_clinic_day");
        return (ToUtcMidnight(date, clock), ToUtcMidnight(date.AddDays(1), clock));
    }

    private static DateTimeOffset ToUtcMidnight(DateOnly date, IClinicClock clock)
    {
        var midnight = date.ToDateTime(TimeOnly.MinValue);
        var probe = new DateTimeOffset(midnight, TimeSpan.Zero);
        var offset = clock.ToClinicTime(probe).Offset;
        return new DateTimeOffset(midnight, offset).ToUniversalTime();
    }
}
