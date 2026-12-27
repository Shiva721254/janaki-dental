namespace Janaki.Proofs.SyntheticComponents.Components.Mobile;

internal static class MobileV6Checks
{
    private static IReadOnlyList<MobilePatient> Patients =>
        new FixtureMobileReadModel().FindPatients("", PatientStatus.All);

    public static int Run() => CheckProfile() + CheckProfileVisibility() + CheckProfileRemoval()
        + CheckSyncBlocked() + CheckSyncTransition() + CheckConflict()
        + CheckSyncClear(MobileMode.Locked) + CheckSyncClear(MobileMode.Unavailable)
        + CheckSyncClear(MobileMode.Denied) + CheckSyncClear(MobileMode.Loading) + CheckAccessAndNavigation();

    private static MobileWorkspaceState PatientWorkspace()
    {
        var state = new MobileWorkspaceState();
        state.Select(MobileSection.Patients);
        return state;
    }

    private static int CheckProfile()
    {
        var state = PatientWorkspace();
        state.OpenPatient("JD-1001", Patients);
        var count = Check(state.SelectedPatient(Patients)?.Name == "Demo Patient A", "selected profile uses visible directory")
            + Check(state.SelectedPatient(Patients)?.Status == PatientStatus.Active, "profile status");
        state.ClosePatient();
        return count + Check(state.SelectedPatientId is null && state.SelectedPatient(Patients) is null, "profile close");
    }

    private static int CheckProfileVisibility()
    {
        var state = PatientWorkspace();
        state.OpenPatient("JD-1001", Patients);
        var count = Check(state.SelectedPatient([]) is null, "missing snapshot never exposes old patient");
        state.OpenPatient("JD-9999", Patients);
        return count + Check(state.SelectedPatientId is null, "non-visible patient fails closed")
            + Check(state.SelectedPatient(Patients) is null, "invalid profile not rendered");
    }

    private static int CheckProfileRemoval()
    {
        var state = PatientWorkspace();
        state.OpenPatient("JD-1001", Patients);
        state.SearchPatients("JD-1002");
        var count = Check(state.SelectedPatientId is null, "submitted query clears profile");
        state.OpenPatient("JD-1004", Patients);
        state.SetPatientFilter(PatientStatus.Active);
        return count + Check(state.SelectedPatientId is null, "filter change clears profile");
    }

    private static int CheckSyncBlocked()
    {
        var state = new MobileWorkspaceState();
        state.OpenPatient("JD-1001", Patients);
        state.SimulateOffline();
        state.QueueDemoMarker();
        state.SimulateReconnect(true);
        return Check(state.SelectedPatientId is null, "profile unavailable in schedule")
            + Check(state.SyncStage == MobileSyncStage.Idle, "simulation unavailable outside patients");
    }

    private static int CheckSyncTransition()
    {
        var state = PatientWorkspace();
        state.QueueDemoMarker();
        var count = Check(state.SyncStage == MobileSyncStage.Idle, "cannot queue without offline simulation");
        state.SimulateOffline();
        state.QueueDemoMarker();
        state.SimulateReconnect(false);
        return count + Check(state.SyncStage == MobileSyncStage.Resolved, "clean reconnect resolves")
            + Check(state.SyncOutcome == MobileSyncOutcome.NoConflict, "clean path outcome");
    }

    private static MobileWorkspaceState ConflictWorkspace()
    {
        var state = PatientWorkspace();
        state.OpenPatient("JD-1001", Patients);
        state.SimulateOffline();
        state.QueueDemoMarker();
        state.SimulateReconnect(true);
        return state;
    }

    private static int CheckConflict()
    {
        var state = ConflictWorkspace();
        var count = Check(state.SyncStage == MobileSyncStage.Conflict && state.SyncOutcome == MobileSyncOutcome.None, "conflict held for decision");
        state.ResolveDemoConflict(MobileSyncOutcome.NoConflict);
        count += Check(state.SyncStage == MobileSyncStage.Conflict, "invalid resolution rejected");
        return count + CheckResolution(MobileSyncOutcome.RetainedRemote)
            + CheckResolution(MobileSyncOutcome.RetainedLocal) + CheckResolution(MobileSyncOutcome.Discarded);
    }

    private static int CheckResolution(MobileSyncOutcome outcome)
    {
        var state = ConflictWorkspace();
        state.ResolveDemoConflict(outcome);
        var count = Check(state.SyncStage == MobileSyncStage.Resolved && state.SyncOutcome == outcome, "explicit simulated resolution");
        state.ResolveDemoConflict(MobileSyncOutcome.RetainedRemote);
        count += Check(state.SyncOutcome == outcome, "completed resolution not overwritten");
        state.ResetDemoSync();
        return count + Check(state.SyncStage == MobileSyncStage.Idle && state.SyncOutcome == MobileSyncOutcome.None, "simulation reset");
    }

    private static int CheckSyncClear(MobileMode mode)
    {
        var state = ConflictWorkspace();
        state.SetMode(mode);
        state.ResolveDemoConflict(MobileSyncOutcome.RetainedLocal);
        state.SimulateOffline();
        return Check(state.SyncStage == MobileSyncStage.Idle && state.SyncOutcome == MobileSyncOutcome.None, "blocked mode clears simulation")
            + Check(state.SelectedPatientId is null && state.SelectedPatient(Patients) is null, "blocked mode clears profile");
    }

    private static int CheckAccessAndNavigation()
    {
        var state = ConflictWorkspace();
        state.SetAccess(MobileAccess.ScheduleOnly);
        var count = Check(state.SyncStage == MobileSyncStage.Idle && state.SelectedPatientId is null, "section scope clears patient workspace");
        state = ConflictWorkspace();
        state.Select(MobileSection.Catalogue);
        return count + Check(state.SyncStage == MobileSyncStage.Idle && state.SelectedPatientId is null, "section navigation clears workspace")
            + Check(state.SelectedPatient(Patients) is null, "profile inaccessible away from directory");
    }

    private static int Check(bool condition, string description)
    {
        if (!condition)
            throw new InvalidOperationException($"Mobile V6 check failed: {description}");
        return 1;
    }
}
