namespace Janaki.Proofs.SyntheticComponents.Components.Mobile;

internal static class MobileV11Checks
{
    private static DateOnly Day => MobileWorkspaceState.DemoDay;
    private static MobileSharedAppointment First => new("LAB-01", Day, new(9, 0), new(9, 30), 1,
        "JD-1001", "Demo Patient A", "T01", MobileSharedAgendaStatus.Scheduled);
    private static MobileSharedAppointment Second => First with { Id = "LAB-02", Chair = 2, Start = new(10, 0), End = new(10, 30) };
    private static MobileSharedAppointment Third => Second with { Id = "LAB-03", Status = MobileSharedAgendaStatus.Completed };

    public static int Run() => CheckChairProjection() + CheckCombinedFilters() + CheckReminderScope()
        + CheckInvalidChair() + CheckProfileScope() + CheckDayScope() + CheckNavigationScope() + CheckAccessScope() + CheckModeScope();

    private static int CheckChairProjection()
    {
        var state = new MobileWorkspaceState();
        var model = new FixedAgenda();
        state.SetSharedChairFilter(MobileSharedChairFilter.Chair2);
        var view = state.SharedAgenda(model);
        return Check(view.Rows.SequenceEqual([Second, Third]), "chair 2 projection")
            + Check(view.Total == 3 && view.Dashboard is { Scheduled: 2, Completed: 1 }, "day totals unaffected")
            + Check(view.Dashboard.Next == Second && model.Reads == 1, "next uses same filtered snapshot");
    }

    private static int CheckCombinedFilters()
    {
        var state = new MobileWorkspaceState();
        var model = new FixedAgenda();
        state.SetSharedChairFilter(MobileSharedChairFilter.Chair1);
        state.SetSharedAgendaFilter(MobileSharedAgendaStatus.Completed);
        var count = Check(state.SharedAgenda(model).Rows.Count == 0, "status and chair combined");
        state.SetSharedChairFilter(MobileSharedChairFilter.Chair2);
        var view = state.SharedAgenda(model);
        return count + Check(view.Rows.SequenceEqual([Third]), "matching completed chair")
            + Check(view.Dashboard.Next is null && view.Dashboard.Completed == 1, "no scheduled candidate but preserved totals");
    }

    private static int CheckReminderScope()
    {
        var state = new MobileWorkspaceState();
        var model = new FixedAgenda();
        var old = state.SharedAgenda(model).Dashboard;
        var count = Check(state.ChangeDailyReminder(First, old.Version, MobileReminderStatus.Acknowledged, model), "fixture marker acknowledged");
        state.SetSharedChairFilter(MobileSharedChairFilter.Chair1);
        var current = state.SharedAgenda(model).Dashboard;
        return count + Check(current.Next == First && current.Reminder == MobileReminderStatus.Pending, "chair change resets even same candidate")
            + Check(!state.ChangeDailyReminder(First, old.Version, MobileReminderStatus.Dismissed, model), "stale chair marker denied")
            + Check(state.ChangeDailyReminder(First, current.Version, MobileReminderStatus.Dismissed, model), "fresh chair marker succeeds");
    }

    private static int CheckInvalidChair()
    {
        var state = new MobileWorkspaceState();
        var model = new FixedAgenda();
        state.SetSharedChairFilter(MobileSharedChairFilter.Chair2);
        var first = state.SharedAgenda(model).Dashboard;
        state.SetSharedChairFilter((MobileSharedChairFilter)99);
        state.SetSharedChairFilter(MobileSharedChairFilter.Chair2);
        return Check(state.SharedChairFilter == MobileSharedChairFilter.Chair2, "invalid chair denied")
            + Check(state.SharedAgenda(model).Dashboard.Version == first.Version, "no-op and invalid filter preserve version");
    }

    private static int CheckProfileScope()
    {
        var state = new MobileWorkspaceState();
        var model = new FixedAgenda();
        state.SetSharedChairFilter(MobileSharedChairFilter.Chair2);
        return Check(!state.CanOpenSharedProfile(First) && state.CanOpenSharedProfile(Second), "profile visibility respects chair")
            + Check(!state.OpenSharedScheduledPatient(First, model, new FixtureMobileReadModel()), "stale profile event denied")
            + Check(model.Reads == 0, "stale filter profile event rejected before read");
    }

    private static int CheckDayScope()
    {
        var state = Filtered();
        state.SelectDay(Day.AddDays(1));
        return Check(state.SharedChairFilter == MobileSharedChairFilter.All, "day scope resets chair");
    }

    private static int CheckNavigationScope()
    {
        var state = Filtered();
        state.Select(MobileSection.Patients);
        state.SetSharedChairFilter(MobileSharedChairFilter.Chair1);
        return Check(state.SharedChairFilter == MobileSharedChairFilter.All, "non-schedule scope resets and prevents mutation");
    }

    private static int CheckAccessScope()
    {
        var state = Filtered();
        state.SetAccess(MobileAccess.DirectoryCatalogue);
        state.SetSharedChairFilter(MobileSharedChairFilter.Chair1);
        var model = new FixedAgenda();
        return Check(state.SharedChairFilter == MobileSharedChairFilter.All, "access resets chair")
            + Check(state.SharedAgenda(model) == MobileSharedAgendaView.Empty && model.Reads == 0, "denied access does not read rows");
    }

    private static int CheckModeScope()
    {
        var state = Filtered();
        state.SetMode(MobileMode.Locked);
        state.SetSharedChairFilter(MobileSharedChairFilter.Chair1);
        var model = new FixedAgenda();
        return Check(state.SharedChairFilter == MobileSharedChairFilter.All, "lock resets chair")
            + Check(state.SharedAgenda(model) == MobileSharedAgendaView.Empty && model.Reads == 0, "locked mode does not read rows");
    }

    private static MobileWorkspaceState Filtered()
    {
        var state = new MobileWorkspaceState();
        state.SetSharedChairFilter(MobileSharedChairFilter.Chair2);
        return state;
    }

    private static int Check(bool condition, string description) => condition ? 1
        : throw new InvalidOperationException($"Mobile V11 check failed: {description}");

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
