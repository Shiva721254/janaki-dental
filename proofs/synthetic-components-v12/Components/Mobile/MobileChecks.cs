namespace Janaki.Proofs.SyntheticComponents.Components.Mobile;

public static class MobileChecks
{
    public static int Run() => CheckAgenda() + CheckDirectory() + CheckCatalogue()
        + CheckAccess() + CheckLocked() + CheckDayBounds() + CheckInvalidPreview() + SharedMobileChecks.Run() + MobileV6Checks.Run() + MobileV7Checks.Run() + MobileV8Checks.Run() + MobileV9Checks.Run() + MobileV10Checks.Run() + MobileV11Checks.Run() + MobileV12Checks.Run();

    private static int CheckAgenda()
    {
        var model = new FixtureMobileReadModel();
        return Check(model.Agenda(MobileWorkspaceState.DemoDay, AppointmentStatus.All).Count == 4, "four demo appointments")
            + Check(model.Agenda(MobileWorkspaceState.DemoDay, AppointmentStatus.Booked).Count == 3, "three booked")
            + Check(model.Agenda(MobileWorkspaceState.DemoDay, AppointmentStatus.Cancelled).Count == 1, "one cancelled")
            + Check(model.Agenda(MobileWorkspaceState.DemoDay.AddDays(-1), AppointmentStatus.All).Count == 0, "empty demo day")
            + Check(model.Agenda(MobileWorkspaceState.DemoDay, AppointmentStatus.All)[0].End == new TimeOnly(9, 0), "fixture duration");
    }

    private static int CheckDirectory()
    {
        var model = new FixtureMobileReadModel();
        return Check(model.FindPatients("", PatientStatus.All).Count == 4, "four fictional patients")
            + Check(model.FindPatients("jd-1002", PatientStatus.All).Single().Id == "JD-1002", "case-insensitive ID")
            + Check(model.FindPatients("Demo Patient D", PatientStatus.Inactive).Count == 1, "combined name and status")
            + Check(model.FindPatients("JD-1002", PatientStatus.Inactive).Count == 0, "status excludes mismatch")
            + Check(model.FindPatients("<invalid>", PatientStatus.All).Count == 0, "nonmatching query");
    }

    private static int CheckCatalogue()
    {
        var model = new FixtureMobileReadModel();
        return Check(model.FindTreatments("").Count == 4, "four fictional services")
            + Check(model.FindTreatments(" cleaning ").Single().DemoFee == 1500m, "fee fixture and trimming")
            + Check(model.FindTreatments("Filling").Single().Duration == 45, "catalogue duration")
            + Check(model.FindTreatments("unknown").Count == 0, "catalogue empty state");
    }

    private static int CheckAccess()
    {
        var state = new MobileWorkspaceState();
        state.SetAccess(MobileAccess.DirectoryCatalogue);
        state.Select(MobileSection.Schedule);
        return Check(!state.CanView(MobileSection.Schedule), "schedule excluded")
            + Check(state.Section == MobileSection.Patients, "first allowed selection retained")
            + Check(state.CanView(MobileSection.Catalogue), "catalogue visible");
    }

    private static MobileWorkspaceState LockedState()
    {
        var state = new MobileWorkspaceState();
        state.SearchPatients("JD-1001");
        state.SearchTreatments("cleaning");
        state.SetMode(MobileMode.Locked);
        state.SetAccess(MobileAccess.DirectoryCatalogue);
        return state;
    }

    private static int CheckLocked()
    {
        var state = LockedState();
        var count = Check(!state.IsAvailable && state.Mode == MobileMode.Locked, "profile change cannot unlock")
            + Check(!state.CanView(MobileSection.Patients), "locked directory inaccessible")
            + Check(state.PatientQuery == "" && state.TreatmentQuery == "", "prior search queries cleared");
        state.Reset();
        return count + Check(state.IsAvailable && state.Section == MobileSection.Schedule, "reset review restores demo");
    }

    private static int CheckDayBounds()
    {
        var state = new MobileWorkspaceState();
        state.SelectDay(MobileWorkspaceState.FirstDay.AddDays(-1));
        var count = Check(state.Day == MobileWorkspaceState.DemoDay, "day bounds");
        state.SelectDay(MobileWorkspaceState.LastDay);
        state.ToggleWeek();
        return count + Check(state.Day == MobileWorkspaceState.LastDay, "valid day selected")
            + Check(state.WeekExpanded, "week summary toggled");
    }

    private static int CheckInvalidPreview()
    {
        var state = new MobileWorkspaceState();
        state.SetAccess((MobileAccess)99);
        var count = Check(!state.IsAvailable && state.Access == MobileAccess.None, "invalid section preview fails closed");
        state.Reset();
        state.SetMode((MobileMode)99);
        return count + Check(!state.IsAvailable && state.Mode == MobileMode.Denied, "invalid mode preview fails closed");
    }
    private static int Check(bool condition, string description)
    {
        if (!condition)
            throw new InvalidOperationException($"Mobile synthetic check failed: {description}");
        return 1;
    }
}


