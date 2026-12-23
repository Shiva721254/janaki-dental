using Janaki.Contracts;

namespace Janaki.Infrastructure.Time;

public sealed class SystemClinicClock : IClinicClock
{
    private const string KathmanduTimeZoneId = "Asia/Kathmandu";
    private readonly TimeZoneInfo _clinicZone;

    public SystemClinicClock()
    {
        _clinicZone = ResolveTimeZone();
    }

    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;

    public string ClinicTimeZoneId => KathmanduTimeZoneId;

    public DateTimeOffset ToClinicTime(DateTimeOffset utcInstant) =>
        TimeZoneInfo.ConvertTime(utcInstant, _clinicZone);

    private static TimeZoneInfo ResolveTimeZone()
    {
        if (TimeZoneInfo.TryFindSystemTimeZoneById(KathmanduTimeZoneId, out var zone))
        {
            return zone;
        }
        return TimeZoneInfo.FindSystemTimeZoneById("Nepal Standard Time");
    }
}
