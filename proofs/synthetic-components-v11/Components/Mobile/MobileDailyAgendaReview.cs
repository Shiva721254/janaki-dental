namespace Janaki.Proofs.SyntheticComponents.Components.Mobile;

public enum MobileReminderStatus { Pending, Acknowledged, Dismissed }

public sealed record MobileDailyAgendaDashboard(int Scheduled, int CheckedIn, int Completed, int Cancelled,
    MobileSharedAppointment? Next, MobileReminderStatus Reminder, long Version)
{
    public static MobileDailyAgendaDashboard Empty { get; } = new(0, 0, 0, 0, null, MobileReminderStatus.Pending, 0);
}

public interface IMobileDailyAgendaReview
{
    MobileDailyAgendaDashboard Project(IReadOnlyList<MobileSharedAppointment> dayRows, IReadOnlyList<MobileSharedAppointment> visibleRows);
    bool Change(MobileSharedAppointment candidate, long version, MobileReminderStatus target);
    void Reset();
}

/// <summary>Ephemeral review marker tied to the first scheduled fictional row, never a clock or notification.</summary>
public sealed class MobileDailyAgendaReview : IMobileDailyAgendaReview
{
    private MobileSharedAppointment? _next;
    private MobileReminderStatus _status;
    private long _version;

    public MobileDailyAgendaDashboard Project(IReadOnlyList<MobileSharedAppointment> dayRows, IReadOnlyList<MobileSharedAppointment> visibleRows)
    {
        var next = visibleRows.FirstOrDefault(row => row.Status == MobileSharedAgendaStatus.Scheduled);
        if (_next != next)
            MoveTo(next);
        return new(Count(dayRows, MobileSharedAgendaStatus.Scheduled), Count(dayRows, MobileSharedAgendaStatus.CheckedIn),
            Count(dayRows, MobileSharedAgendaStatus.Completed), Count(dayRows, MobileSharedAgendaStatus.Cancelled),
            _next, _status, _version);
    }

    public bool Change(MobileSharedAppointment candidate, long version, MobileReminderStatus target)
    {
        if (_next is null || candidate != _next || version != _version || _status != MobileReminderStatus.Pending ||
            target is not (MobileReminderStatus.Acknowledged or MobileReminderStatus.Dismissed))
            return false;
        _status = target;
        return true;
    }

    public void Reset() => MoveTo(null);

    private void MoveTo(MobileSharedAppointment? next)
    {
        _next = next;
        _status = MobileReminderStatus.Pending;
        _version++;
    }

    private static int Count(IReadOnlyList<MobileSharedAppointment> rows, MobileSharedAgendaStatus status) =>
        rows.Count(row => row.Status == status);
}
