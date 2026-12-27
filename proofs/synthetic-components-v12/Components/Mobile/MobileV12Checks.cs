using Janaki.Proofs.SyntheticComponents.Appointments;

namespace Janaki.Proofs.SyntheticComponents.Components.Mobile;

internal static class MobileV12Checks
{
    private static DateOnly Day => MobileWorkspaceState.DemoDay;
    private static FixtureMobileReadModel Directory => new();
    private static MobileSharedAppointment First => new("LAB-01", Day, new(9, 0), new(9, 30), 1,
        "JD-1001", "Demo Patient A", "T01", MobileSharedAgendaStatus.Scheduled);
    private static MobileSharedAppointment Second => new("LAB-02", Day, new(10, 0), new(10, 45), 2,
        "JD-1002", "Demo Patient B", "T02", MobileSharedAgendaStatus.Scheduled);
    private static MobileSharedAppointment Third => Second with { Id = "LAB-03", Status = MobileSharedAgendaStatus.Completed };

    public static int Run() => CheckSearch() + CheckCombined() + CheckReminder() + CheckEquivalentQuery()
        + CheckBound() + CheckProfile() + CheckMalformedEvent() + CheckConnectedMarker() + CheckDay() + CheckAccess() + CheckLock();

    private static int CheckSearch()
    {
        var state = new MobileWorkspaceState();
        var agenda = new FixedAgenda();
        state.SetSharedAgendaQuery("  demo PATIENT B  ");
        var view = state.SharedAgenda(agenda);
        var count = Check(view.Rows.SequenceEqual([Second, Third]), "trimmed insensitive name search")
            + Check(view.Total == 3 && view.Dashboard is { Scheduled: 2, Completed: 1 }, "search keeps unfiltered totals")
            + Check(view.Dashboard.Next == Second && agenda.Reads == 1, "next and results use one snapshot");
        state.SetSharedAgendaQuery("lab-01");
        return count + Check(state.SharedAgenda(agenda).Rows.SequenceEqual([First]), "appointment ID search");
    }

    private static int CheckCombined()
    {
        var state = new MobileWorkspaceState();
        var agenda = new FixedAgenda();
        state.SetSharedAgendaQuery("jd-1002");
        state.SetSharedChairFilter(MobileSharedChairFilter.Chair2);
        state.SetSharedAgendaFilter(MobileSharedAgendaStatus.Completed);
        var count = Check(state.SharedAgenda(agenda).Rows.SequenceEqual([Third]), "ID combined with chair and status");
        state.SetSharedAgendaQuery("nonmatching");
        var empty = state.SharedAgenda(agenda);
        return count + Check(empty.Rows.Count == 0 && empty.Total == 3 && empty.Dashboard.Next is null, "search empty; totals retained");
    }

    private static int CheckReminder()
    {
        var state = new MobileWorkspaceState();
        var agenda = new FixedAgenda();
        var first = state.SharedAgenda(agenda).Dashboard;
        var count = Check(state.ChangeDailyReminder(First, first.Version, MobileReminderStatus.Acknowledged, agenda), "initial marker acknowledged");
        state.SetSharedAgendaQuery("JD-1001");
        var queried = state.SharedAgenda(agenda).Dashboard;
        return count + Check(queried.Next == First && queried.Reminder == MobileReminderStatus.Pending, "search resets even same candidate")
            + Check(!state.ChangeDailyReminder(First, first.Version, MobileReminderStatus.Dismissed, agenda), "stale search marker rejected")
            + Check(state.ChangeDailyReminder(First, queried.Version, MobileReminderStatus.Dismissed, agenda), "current search marker accepted");
    }

    private static int CheckEquivalentQuery()
    {
        var state = new MobileWorkspaceState();
        var agenda = new FixedAgenda();
        state.SetSharedAgendaQuery("JD-1002");
        var old = state.SharedAgenda(agenda).Dashboard;
        state.SetSharedAgendaQuery("  jd-1002 ");
        var fresh = state.SharedAgenda(agenda).Dashboard;
        return Check(fresh.Version == old.Version && fresh.Next == old.Next, "equivalent query preserves marker version")
            + Check(state.SharedAgendaQuery == "  jd-1002 ", "raw input supports spaces while typing");
    }

    private static int CheckBound()
    {
        var state = new MobileWorkspaceState();
        var agenda = new FixedAgenda();
        state.SetSharedAgendaQuery("LAB-02");
        state.SetSharedAgendaQuery(new string('x', MobileWorkspaceState.SharedAgendaQueryLimit + 1));
        var count = Check(state.SharedAgenda(agenda).Rows.SequenceEqual([Second]), "oversized input rejected without changing search");
        state.SetSharedAgendaQuery(null);
        return count + Check(state.SharedAgenda(agenda).Rows.Count == 3 && state.SharedAgendaQuery == "", "empty search clears filter");
    }

    private static int CheckProfile()
    {
        var state = new MobileWorkspaceState();
        var agenda = new FixedAgenda();
        state.SetSharedAgendaQuery("LAB-02");
        var count = Check(!state.CanOpenSharedProfile(First) && state.CanOpenSharedProfile(Second), "profile action honors query")
            + Check(!state.OpenSharedScheduledPatient(First, agenda, Directory) && agenda.Reads == 0, "excluded event denied before read");
        count += Check(state.OpenSharedScheduledPatient(Second, agenda, Directory), "matching exact shared row opens profile");
        return count + Check(state.SelectedPatientId == Second.PatientId && state.PatientQuery == Second.PatientId, "profile scoped to exact patient")
            + Check(state.SharedAgendaQuery == "", "leaving agenda clears search");
    }

    private static int CheckMalformedEvent()
    {
        var state = Searched();
        var agenda = new FixedAgenda();
        var invalid = First with { PatientName = null! };
        return Check(!state.CanOpenSharedProfile(invalid), "malformed candidate hidden before text matching")
            + Check(!state.OpenSharedScheduledPatient(invalid, agenda, Directory) && agenda.Reads == 0, "malformed candidate rejected before read");
    }

    private static int CheckConnectedMarker()
    {
        var state = new MobileWorkspaceState();
        var agenda = new MobileSharedAgendaReadModel(new AppointmentService(new InMemoryAppointmentRepository()), Directory);
        var before = agenda.GetDay(Day).ToArray();
        state.SetSharedAgendaQuery("JD-1001");
        var selected = state.SharedAgenda(agenda).Rows.Single();
        var count = Check(state.OpenSharedScheduledPatient(selected, agenda, Directory), "connected sample profile opens from search");
        state.SimulateOffline();
        state.QueueDemoMarker();
        return count + CheckConnectedReturn(state, agenda, before);
    }

    private static int CheckConnectedReturn(MobileWorkspaceState state, MobileSharedAgendaReadModel agenda, MobileSharedAppointment[] before)
    {
        var count = Check(state.SyncStage == MobileSyncStage.Queued, "sample profile supports marker simulation");
        count += Check(state.ReturnToSchedule(), "explicit return from searched profile");
        return count + Check(state.SharedAgendaQuery == "" && state.PatientQuery == "" && state.SyncStage == MobileSyncStage.Idle, "return clears identity and marker")
            + Check(agenda.GetDay(Day).SequenceEqual(before), "simulation and search never mutate shared appointment rows");
    }

    private static int CheckDay()
    {
        var state = Searched();
        state.SelectDay(Day.AddDays(1));
        return Check(state.SharedAgendaQuery == "", "day change clears search");
    }

    private static int CheckAccess()
    {
        var state = Searched();
        state.SetAccess(MobileAccess.DirectoryCatalogue);
        state.SetSharedAgendaQuery("LAB-02");
        var agenda = new FixedAgenda();
        return Check(state.SharedAgendaQuery == "", "access change clears and blocks query")
            + Check(state.SharedAgenda(agenda) == MobileSharedAgendaView.Empty && agenda.Reads == 0, "denied access does not read rows");
    }

    private static int CheckLock()
    {
        var state = Searched();
        state.SetMode(MobileMode.Locked);
        state.SetSharedAgendaQuery("LAB-02");
        var agenda = new FixedAgenda();
        return Check(state.SharedAgendaQuery == "", "lock clears and blocks search")
            + Check(state.SharedAgenda(agenda) == MobileSharedAgendaView.Empty && agenda.Reads == 0, "locked mode does not read rows");
    }

    private static MobileWorkspaceState Searched()
    {
        var state = new MobileWorkspaceState();
        state.SetSharedAgendaQuery("LAB-01");
        return state;
    }

    private static int Check(bool passed, string description) => passed ? 1
        : throw new InvalidOperationException($"Mobile V12 check failed: {description}");

    private sealed class FixedAgenda : IMobileSharedAgendaReadModel
    {
        public int Reads { get; private set; }
        public IReadOnlyList<MobileSharedAppointment> GetDay(DateOnly day)
        {
            Reads++;
            return [First, Second, Third];
        }
    }
}
