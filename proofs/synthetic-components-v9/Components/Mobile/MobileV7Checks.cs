namespace Janaki.Proofs.SyntheticComponents.Components.Mobile;

internal static class MobileV7Checks
{
    private static FixtureMobileReadModel Model => new();
    private static TimeOnly OpeningSlot => new(8, 30);

    public static int Run() => CheckTaskTransitions() + CheckTaskInvalidTransitions() + CheckTaskReset()
        + CheckTaskScope() + CheckTaskDay() + CheckProfileNavigation() + CheckProfileRestrictions()
        + CheckProfileClearing() + CheckProfileDayAndFilter();

    private static MobileTaskStatus Status(MobileWorkspaceState state, string id) =>
        state.DailyTasks.Single(task => task.Id == id).Status;

    private static int CheckTaskTransitions()
    {
        var state = new MobileWorkspaceState();
        var count = Check(state.DailyTasks.Count == 3 && state.DailyTasks.All(task => task.Status == MobileTaskStatus.Pending), "fixed pending markers");
        state.ChangeDailyTask("opening", MobileTaskStatus.Missed);
        count += Check(Status(state, "opening") == MobileTaskStatus.Missed, "manual missed simulation");
        state.ChangeDailyTask("opening", MobileTaskStatus.AcknowledgedMissed);
        state.ChangeDailyTask("agenda", MobileTaskStatus.Completed);
        return count + Check(Status(state, "opening") == MobileTaskStatus.AcknowledgedMissed, "missed stays acknowledged")
            + Check(Status(state, "agenda") == MobileTaskStatus.Completed, "explicit completion marker")
            + Check(Status(state, "closing") == MobileTaskStatus.Pending, "independent tasks");
    }

    private static int CheckTaskInvalidTransitions()
    {
        var state = new MobileWorkspaceState();
        state.ChangeDailyTask("unknown", MobileTaskStatus.Completed);
        state.ChangeDailyTask("opening", MobileTaskStatus.AcknowledgedMissed);
        state.ChangeDailyTask("agenda", (MobileTaskStatus)99);
        var count = Check(state.DailyTasks.Count == 3 && state.DailyTasks.All(task => task.Status == MobileTaskStatus.Pending), "invalid task and transition ignored");
        state.ChangeDailyTask("closing", MobileTaskStatus.Missed);
        state.ChangeDailyTask("closing", MobileTaskStatus.Completed);
        return count + Check(Status(state, "closing") == MobileTaskStatus.Missed, "missed cannot be silently completed");
    }

    private static int CheckTaskReset()
    {
        var state = new MobileWorkspaceState();
        state.ChangeDailyTask("opening", MobileTaskStatus.Completed);
        state.ChangeDailyTask("opening", MobileTaskStatus.Missed);
        var count = Check(Status(state, "opening") == MobileTaskStatus.Completed, "completion cannot be overwritten");
        state.ResetDailyTasks();
        return count + Check(state.DailyTasks.All(task => task.Status == MobileTaskStatus.Pending), "manual reset");
    }

    private static int CheckTaskDay()
    {
        var state = new MobileWorkspaceState();
        state.ChangeDailyTask("opening", MobileTaskStatus.Missed);
        state.SelectDay(MobileWorkspaceState.DemoDay);
        var count = Check(Status(state, "opening") == MobileTaskStatus.Missed, "same day does not reset");
        state.SelectDay(MobileWorkspaceState.LastDay);
        return count + Check(state.DailyTasks.All(task => task.Status == MobileTaskStatus.Pending), "changed date resets fictional tasks");
    }

    private static int CheckTaskScope()
    {
        var state = new MobileWorkspaceState();
        state.ChangeDailyTask("opening", MobileTaskStatus.Missed);
        state.Select(MobileSection.Patients);
        state.ChangeDailyTask("agenda", MobileTaskStatus.Completed);
        var count = Check(state.DailyTasks.Count == 0, "patient section hides tasks");
        state.Select(MobileSection.Schedule);
        return count + Check(state.DailyTasks.All(task => task.Status == MobileTaskStatus.Pending), "navigation clears markers")
            + CheckTaskLock() + CheckTaskAccess();
    }

    private static int CheckTaskLock()
    {
        var state = new MobileWorkspaceState();
        state.ChangeDailyTask("opening", MobileTaskStatus.Missed);
        state.SetMode(MobileMode.Locked);
        state.ChangeDailyTask("opening", MobileTaskStatus.Completed);
        var count = Check(state.DailyTasks.Count == 0, "lock hides markers");
        state.Reset();
        return count + Check(state.DailyTasks.All(task => task.Status == MobileTaskStatus.Pending), "lock clears markers");
    }

    private static int CheckTaskAccess()
    {
        var state = new MobileWorkspaceState();
        state.ChangeDailyTask("agenda", MobileTaskStatus.Completed);
        state.SetAccess(MobileAccess.DirectoryCatalogue);
        var count = Check(state.DailyTasks.Count == 0, "directory-only scope hides tasks");
        state.SetAccess(MobileAccess.ScheduleOnly);
        return count + Check(state.DailyTasks.All(task => task.Status == MobileTaskStatus.Pending), "scope change clears markers");
    }

    private static int CheckProfileNavigation()
    {
        var state = new MobileWorkspaceState();
        state.ChangeDailyTask("agenda", MobileTaskStatus.Completed);
        var count = Check(state.OpenScheduledPatient("JD-1001", OpeningSlot, Model), "visible appointment opens profile")
            + Check(state.Section == MobileSection.Patients && state.ProfileFromSchedule, "scheduled profile navigates to directory")
            + Check(state.PatientQuery == "JD-1001" && state.SelectedPatientId == "JD-1001", "exact directory identity")
            + Check(state.SelectedPatient(Model.FindPatients("JD-1001", PatientStatus.All))?.Name == "Demo Patient A", "read-only visible projection");
        return count + Check(state.ReturnToSchedule(), "explicit return to schedule")
            + Check(state.DailyTasks.All(task => task.Status == MobileTaskStatus.Pending), "schedule navigation clears markers");
    }

    private static int CheckProfileRestrictions()
    {
        var state = new MobileWorkspaceState();
        var count = Check(!state.OpenScheduledPatient("JD-9999", OpeningSlot, Model), "unknown patient not opened")
            + Check(!state.OpenScheduledPatient("JD-1002", OpeningSlot, Model), "wrong appointment time rejected");
        state.SetAccess(MobileAccess.ScheduleOnly);
        count += Check(!state.CanOpenScheduleProfile && !state.OpenScheduledPatient("JD-1001", OpeningSlot, Model), "schedule-only denies profile");
        state.SetMode(MobileMode.Locked);
        return count + Check(!state.OpenScheduledPatient("JD-1001", OpeningSlot, Model), "locked mode denies profile");
    }

    private static int CheckProfileClearing()
    {
        var state = new MobileWorkspaceState();
        state.OpenScheduledPatient("JD-1001", OpeningSlot, Model);
        state.SetMode(MobileMode.Unavailable);
        return Check(!state.ProfileFromSchedule && state.SelectedPatientId is null && state.PatientQuery == "", "blocked mode clears scheduled profile")
            + Check(!state.ReturnToSchedule(), "blocked mode denies return action");
    }

    private static int CheckProfileDayAndFilter()
    {
        var state = new MobileWorkspaceState();
        state.SetAgendaFilter(AppointmentStatus.Cancelled);
        var count = Check(!state.OpenScheduledPatient("JD-1001", OpeningSlot, Model), "filtered booked appointment unavailable");
        state.SetAgendaFilter(AppointmentStatus.Booked);
        state.SelectDay(MobileWorkspaceState.DemoDay.AddDays(1));
        count += Check(!state.OpenScheduledPatient("JD-1001", OpeningSlot, Model), "wrong day denied");
        count += Check(state.OpenScheduledPatient("JD-1002", OpeningSlot, Model) && state.ReturnToSchedule(), "next-day visible profile opens and returns");
        return count + Check(state.Day == MobileWorkspaceState.DemoDay.AddDays(1) && state.AgendaFilter == AppointmentStatus.Booked, "return preserves day and agenda filter")
            + Check(state.SelectedPatientId is null && state.PatientQuery == "", "return clears profile and query");
    }

    private static int Check(bool condition, string description)
    {
        if (!condition)
            throw new InvalidOperationException($"Mobile V7 check failed: {description}");
        return 1;
    }
}
