using Janaki.Proofs.SyntheticComponents.Appointments;

namespace Janaki.Proofs.SyntheticComponents.Components.Mobile;

internal static class MobileV10Checks
{
    private static DateOnly Day => MobileWorkspaceState.DemoDay;
    private static MobileSharedAppointment First => new("LAB-02", Day, new(9, 45), new(10, 30), 1,
        "JD-1002", "Demo Patient B", "T02", MobileSharedAgendaStatus.Scheduled);

    public static int Run() => CheckFixtureCounts() + CheckFilter() + CheckControl() + CheckDismissal()
        + CheckSnapshot() + CheckDuplicate() + CheckOrdering() + CheckNavigation() + CheckDayReset()
        + CheckAccessReset() + CheckModeReset() + CheckReadOnly();

    private static int CheckFixtureCounts()
    {
        var state = new MobileWorkspaceState();
        var agenda = new MobileSharedAgendaReadModel(new AppointmentService(new InMemoryAppointmentRepository()), new FixtureMobileReadModel());
        var view = state.SharedAgenda(agenda);
        return Check(view.Total == 4 && view.Rows.Count == 4, "fixture exact total")
            + Check(view.Dashboard is { Scheduled: 2, CheckedIn: 1, Completed: 1, Cancelled: 0 }, "fixture exact status counts")
            + Check(view.Dashboard.Next == First, "next is first scheduled not first row or clock")
            + Check(view.Dashboard.Reminder == MobileReminderStatus.Pending, "new reminder pending");
    }

    private static int CheckFilter()
    {
        var state = new MobileWorkspaceState();
        var agenda = new FixedAgenda([First, First with { Id = "LAB-01", Status = MobileSharedAgendaStatus.Completed }]);
        state.SetSharedAgendaFilter(MobileSharedAgendaStatus.Completed);
        var view = state.SharedAgenda(agenda);
        var count = Check(view.Rows.Count == 1 && view.Dashboard.Next is null, "completed filter has no next")
            + Check(view.Dashboard is { Scheduled: 1, Completed: 1 }, "counts remain full day");
        state.SetSharedAgendaFilter(MobileSharedAgendaStatus.All);
        return count + Check(state.SharedAgenda(agenda).Dashboard.Next == First, "all filter restores next");
    }

    private static int CheckControl()
    {
        var state = new MobileWorkspaceState();
        var agenda = new FixedAgenda([First]);
        var view = state.SharedAgenda(agenda).Dashboard;
        var count = Check(!state.ChangeDailyReminder(First, view.Version, MobileReminderStatus.Pending, agenda), "no invalid transition")
            + Check(!state.ChangeDailyReminder(First, view.Version - 1, MobileReminderStatus.Acknowledged, agenda), "stale version denied")
            + Check(state.ChangeDailyReminder(First, view.Version, MobileReminderStatus.Acknowledged, agenda), "ack succeeds once");
        return count + Check(state.SharedAgenda(agenda).Dashboard.Reminder == MobileReminderStatus.Acknowledged, "ack retained")
            + Check(!state.ChangeDailyReminder(First, view.Version, MobileReminderStatus.Dismissed, agenda), "terminal ack denies dismiss");
    }

    private static int CheckDismissal()
    {
        var state = new MobileWorkspaceState();
        var agenda = new FixedAgenda([First]);
        var view = state.SharedAgenda(agenda).Dashboard;
        var count = Check(state.ChangeDailyReminder(First, view.Version, MobileReminderStatus.Dismissed, agenda), "explicit dismiss succeeds")
            + Check(state.SharedAgenda(agenda).Dashboard.Reminder == MobileReminderStatus.Dismissed, "dismiss retained");
        state.SetSharedAgendaFilter(MobileSharedAgendaStatus.Scheduled);
        return count + Check(state.SharedAgenda(agenda).Dashboard.Reminder == MobileReminderStatus.Pending, "filter change resets reminder")
            + Check(!state.ChangeDailyReminder(First, view.Version, MobileReminderStatus.Acknowledged, agenda), "filter invalidates old event");
    }

    private static int CheckSnapshot()
    {
        var state = new MobileWorkspaceState();
        var agenda = new FixedAgenda([First]);
        var view = state.SharedAgenda(agenda).Dashboard;
        agenda.Rows = [First with { Start = new(9, 50) }];
        var count = Check(!state.ChangeDailyReminder(First, view.Version, MobileReminderStatus.Acknowledged, agenda), "same ID changed snapshot denied");
        var fresh = state.SharedAgenda(agenda).Dashboard;
        return count + Check(fresh.Next == agenda.Rows[0] && fresh.Version != view.Version, "fresh exact snapshot projected")
            + Check(fresh.Reminder == MobileReminderStatus.Pending, "changed snapshot resets");
    }

    private static int CheckDuplicate()
    {
        var state = new MobileWorkspaceState();
        var agenda = new FixedAgenda([First, First, First with { Id = "BAD-DAY", Day = Day.AddDays(1) },
            First with { Id = "BAD-STATUS", Status = MobileSharedAgendaStatus.All }, First with { Id = "BAD-TIME", End = First.Start }]);
        var view = state.SharedAgenda(agenda);
        return Check(view.Total == 0 && view.Rows.Count == 0 && view.Dashboard.Next is null, "ambiguous and malformed rows excluded")
            + Check(view.Dashboard is { Scheduled: 0, CheckedIn: 0, Completed: 0, Cancelled: 0 }, "no invalid counts")
            + Check(agenda.Reads == 1, "projection reads precisely one snapshot");
    }

    private static int CheckOrdering()
    {
        var state = new MobileWorkspaceState();
        var later = First with { Id = "LAB-04", Start = new(13, 0), End = new(13, 20) };
        var agenda = new FixedAgenda([later, First with { Id = "LAB-03" }, First]);
        var view = state.SharedAgenda(agenda);
        return Check(view.Dashboard.Next == First && view.Rows[0] == First, "deterministic time and ordinal ID ordering")
            + Check(!state.ChangeDailyReminder(later, view.Dashboard.Version, MobileReminderStatus.Acknowledged, agenda), "non-next row denied");
    }

    private static int CheckNavigation()
    {
        var state = new MobileWorkspaceState();
        var agenda = new FixedAgenda([First]);
        var old = Mark(state, agenda);
        state.Select(MobileSection.Patients);
        var reads = agenda.Reads;
        var count = Check(state.SharedAgenda(agenda) == MobileSharedAgendaView.Empty, "other section no dashboard")
            + Check(!state.ChangeDailyReminder(First, old.Version, MobileReminderStatus.Dismissed, agenda) && agenda.Reads == reads, "no read or write outside schedule");
        state.Select(MobileSection.Schedule);
        return count + CheckReset(state, agenda, old);
    }

    private static int CheckDayReset()
    {
        var state = new MobileWorkspaceState();
        var agenda = new FixedAgenda([First]);
        var old = Mark(state, agenda);
        state.SelectDay(Day.AddDays(1));
        var count = Check(state.SharedAgenda(agenda).Dashboard.Next is null, "other day empty")
            + Check(!state.ChangeDailyReminder(First, old.Version, MobileReminderStatus.Dismissed, agenda), "wrong day denied");
        state.SelectDay(Day);
        return count + CheckReset(state, agenda, old);
    }

    private static int CheckAccessReset()
    {
        var state = new MobileWorkspaceState();
        var agenda = new FixedAgenda([First]);
        var old = Mark(state, agenda);
        state.SetAccess(MobileAccess.DirectoryCatalogue);
        var reads = agenda.Reads;
        var count = Check(state.SharedAgenda(agenda) == MobileSharedAgendaView.Empty && agenda.Reads == reads, "directory-only denies projection");
        state.SetAccess(MobileAccess.ScheduleOnly);
        return count + CheckReset(state, agenda, old);
    }

    private static int CheckModeReset()
    {
        var state = new MobileWorkspaceState();
        var agenda = new FixedAgenda([First]);
        var old = Mark(state, agenda);
        state.SetMode(MobileMode.Locked);
        var reads = agenda.Reads;
        var count = Check(state.SharedAgenda(agenda) == MobileSharedAgendaView.Empty && agenda.Reads == reads, "locked projection denied");
        state.SetMode(MobileMode.Ready);
        return count + CheckReset(state, agenda, old);
    }

    private static int CheckReadOnly()
    {
        var service = new AppointmentService(new InMemoryAppointmentRepository());
        var agenda = new MobileSharedAgendaReadModel(service, new FixtureMobileReadModel());
        var state = new MobileWorkspaceState();
        var before = service.GetDay(Day).ToArray();
        Mark(state, agenda);
        return Check(before.SequenceEqual(service.GetDay(Day)), "reminder acknowledgement does not mutate appointment service")
            + Check(state.SharedAgenda(agenda).Dashboard is { Scheduled: 2, CheckedIn: 1, Completed: 1, Cancelled: 0 }, "counts unchanged");
    }

    private static MobileDailyAgendaDashboard Mark(MobileWorkspaceState state, IMobileSharedAgendaReadModel agenda)
    {
        var view = state.SharedAgenda(agenda).Dashboard;
        if (!state.ChangeDailyReminder(First, view.Version, MobileReminderStatus.Acknowledged, agenda))
            throw new InvalidOperationException("V10 setup acknowledgement failed.");
        return view;
    }

    private static int CheckReset(MobileWorkspaceState state, FixedAgenda agenda, MobileDailyAgendaDashboard old) =>
        Check(state.SharedAgenda(agenda).Dashboard.Reminder == MobileReminderStatus.Pending, "scope restores pending")
        + Check(!state.ChangeDailyReminder(First, old.Version, MobileReminderStatus.Dismissed, agenda), "scope invalidates stale event");

    private static int Check(bool condition, string description) => condition ? 1
        : throw new InvalidOperationException($"Mobile V10 check failed: {description}");

    private sealed class FixedAgenda(IReadOnlyList<MobileSharedAppointment> rows) : IMobileSharedAgendaReadModel
    {
        public IReadOnlyList<MobileSharedAppointment> Rows { get; set; } = rows;
        public int Reads { get; private set; }

        public IReadOnlyList<MobileSharedAppointment> GetDay(DateOnly day)
        {
            Reads++;
            return Rows;
        }
    }
}
