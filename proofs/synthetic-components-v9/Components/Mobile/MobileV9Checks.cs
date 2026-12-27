using Janaki.Proofs.SyntheticComponents.Appointments;

namespace Janaki.Proofs.SyntheticComponents.Components.Mobile;

internal static class MobileV9Checks
{
    private static DateOnly Day => MobileWorkspaceState.DemoDay;
    private static FixtureMobileReadModel Directory => new();
    private static MobileSharedAppointment SeedRow => new("LAB-01", Day, new(9, 0), new(9, 30), 1,
        "JD-1001", "Demo Patient A", "T01", MobileSharedAgendaStatus.Completed);

    public static int Run() => CheckSharedNavigation() + CheckSharedGate() + CheckExactRow() + CheckDirectoryIdentity()
        + CheckSharedScopeClear() + CheckQueueReview() + CheckWithdrawalGate() + CheckReviewReset() + CheckReconnect();

    private static int CheckSharedNavigation()
    {
        var state = new MobileWorkspaceState();
        var service = new AppointmentService(new InMemoryAppointmentRepository());
        var agenda = new MobileSharedAgendaReadModel(service, Directory);
        var row = agenda.GetDay(Day).Single(item => item.Id == "LAB-01");
        var count = Check(state.OpenSharedScheduledPatient(row, agenda, Directory), "exact shared row opens directory");
        count += Check(state.SharedProfileAppointmentId == row.Id && state.ProfileFromSchedule && state.Section == MobileSection.Patients, "shared origin tagged");
        count += Check(state.SelectedPatientId == row.PatientId && state.PatientQuery == row.PatientId, "exact directory identity selected");
        return count + Check(state.ReturnToSchedule(), "explicit return") + CheckSharedReturn(state);
    }

    private static int CheckSharedReturn(MobileWorkspaceState state) =>
        Check(state.Day == Day && state.Section == MobileSection.Schedule, "return preserves day")
        + Check(state.SharedProfileAppointmentId is null && state.SelectedPatientId is null && state.PatientQuery == "", "return clears temporary identity");

    private static int CheckSharedGate()
    {
        var state = new MobileWorkspaceState();
        var agenda = new FixedAgenda([SeedRow]);
        state.SetAccess(MobileAccess.ScheduleOnly);
        var count = Check(!state.OpenSharedScheduledPatient(SeedRow, agenda, Directory), "schedule-only denies profile");
        state.SetAccess(MobileAccess.All);
        state.SetMode(MobileMode.Locked);
        return count + Check(!state.OpenSharedScheduledPatient(SeedRow, agenda, Directory), "locked mode denies profile")
            + Check(agenda.Reads == 0, "blocked requests do not read agenda");
    }

    private static int CheckExactRow()
    {
        var state = new MobileWorkspaceState();
        var row = SeedRow;
        var agenda = new FixedAgenda([row]);
        var count = Check(!state.OpenSharedScheduledPatient(row with { Start = new(8, 0) }, agenda, Directory), "stale snapshot rejected");
        count += Check(!state.OpenSharedScheduledPatient(row with { Id = "LAB-99" }, agenda, Directory), "unrecognized appointment rejected");
        count += Check(!state.OpenSharedScheduledPatient(row, new FixedAgenda([row, row]), Directory), "ambiguous duplicate rejected");
        return count + CheckVisibility(state, agenda, row);
    }

    private static int CheckVisibility(MobileWorkspaceState state, FixedAgenda agenda, MobileSharedAppointment row)
    {
        state.SetSharedAgendaFilter(MobileSharedAgendaStatus.Scheduled);
        var count = Check(!state.OpenSharedScheduledPatient(row, agenda, Directory), "filtered row rejected");
        state.SetSharedAgendaFilter(MobileSharedAgendaStatus.All);
        state.SelectDay(Day.AddDays(1));
        count += Check(!state.OpenSharedScheduledPatient(row, agenda, Directory), "wrong day denied");
        state.SelectDay(Day);
        var cancelled = row with { Status = MobileSharedAgendaStatus.Cancelled };
        return count + Check(!state.OpenSharedScheduledPatient(cancelled, new FixedAgenda([cancelled]), Directory), "cancelled appointment has no profile action");
    }

    private static int CheckDirectoryIdentity()
    {
        var state = new MobileWorkspaceState();
        var row = SeedRow with { PatientId = "JD-9999" };
        var count = Check(!state.OpenSharedScheduledPatient(row, new FixedAgenda([row]), Directory), "missing exact directory patient denied");
        row = SeedRow with { PatientName = "Different fictional name" };
        count += Check(!state.OpenSharedScheduledPatient(row, new FixedAgenda([row]), Directory), "inconsistent identity denied");
        return count + Check(state.Section == MobileSection.Schedule && state.SharedProfileAppointmentId is null, "denied selection leaves workspace unchanged");
    }

    private static int CheckSharedScopeClear()
    {
        var state = new MobileWorkspaceState();
        var agenda = new FixedAgenda([SeedRow]);
        state.OpenSharedScheduledPatient(SeedRow, agenda, Directory);
        state.SetPatientFilter(PatientStatus.Active);
        var count = Check(state.SharedProfileAppointmentId is null && state.PatientQuery == "", "filter invalidates shared origin and temporary query");
        state.Select(MobileSection.Schedule);
        state.OpenSharedScheduledPatient(SeedRow, agenda, Directory);
        state.SetMode(MobileMode.Locked);
        return count + Check(state.SharedProfileAppointmentId is null && !state.ProfileFromSchedule && state.SelectedPatientId is null, "lock clears shared origin");
    }

    private static MobileWorkspaceState QueueWorkspace()
    {
        var state = new MobileWorkspaceState();
        state.Select(MobileSection.Patients);
        state.SimulateOffline();
        state.QueueDemoMarker();
        return state;
    }

    private static int CheckQueueReview()
    {
        var state = QueueWorkspace();
        state.ReviewDemoMarker();
        var count = Check(state.MarkerReviewOpen && state.SyncStage == MobileSyncStage.Queued, "review never reconnects");
        state.CloseDemoMarkerReview();
        count += Check(!state.MarkerReviewOpen && state.SyncStage == MobileSyncStage.Queued, "close retains queued marker");
        state.ReviewDemoMarker();
        state.WithdrawDemoMarker();
        return count + Check(!state.MarkerReviewOpen && state.SyncStage == MobileSyncStage.Offline && state.SyncOutcome == MobileSyncOutcome.None, "withdraw returns to offline without outcome");
    }

    private static int CheckWithdrawalGate()
    {
        var state = QueueWorkspace();
        state.WithdrawDemoMarker();
        var count = Check(state.SyncStage == MobileSyncStage.Queued, "withdraw requires explicit review");
        state.ReviewDemoMarker();
        state.WithdrawDemoMarker();
        state.SimulateReconnect(true);
        return count + Check(state.SyncStage == MobileSyncStage.Offline, "withdrawn marker cannot reconnect") + CheckRequeue(state);
    }

    private static int CheckRequeue(MobileWorkspaceState state)
    {
        state.QueueDemoMarker();
        state.SimulateReconnect(false);
        return Check(state.SyncStage == MobileSyncStage.Resolved && state.SyncOutcome == MobileSyncOutcome.NoConflict, "explicit requeue can reconnect");
    }

    private static int CheckReviewReset()
    {
        var state = QueueWorkspace();
        state.ReviewDemoMarker();
        state.SetAccess(MobileAccess.ScheduleOnly);
        state.ReviewDemoMarker();
        var count = Check(!state.MarkerReviewOpen && state.SyncStage == MobileSyncStage.Idle, "access resets marker review");
        state = QueueWorkspace();
        state.ReviewDemoMarker();
        state.ResetDemoSync();
        return count + Check(!state.MarkerReviewOpen && state.SyncStage == MobileSyncStage.Idle, "manual reset closes review");
    }

    private static int CheckReconnect()
    {
        var state = QueueWorkspace();
        state.ReviewDemoMarker();
        state.SimulateReconnect(true);
        var count = Check(!state.MarkerReviewOpen && state.SyncStage == MobileSyncStage.Conflict, "reconnect closes queue review and holds conflict");
        state.ResolveDemoConflict(MobileSyncOutcome.RetainedRemote);
        state.ReviewDemoMarker();
        return count + Check(!state.MarkerReviewOpen && state.SyncOutcome == MobileSyncOutcome.RetainedRemote, "resolved marker cannot reopen queue review");
    }

    private static int Check(bool condition, string description) => condition ? 1
        : throw new InvalidOperationException($"Mobile V9 check failed: {description}");

    private sealed class FixedAgenda(IReadOnlyList<MobileSharedAppointment> rows) : IMobileSharedAgendaReadModel
    {
        public int Reads { get; private set; }
        public IReadOnlyList<MobileSharedAppointment> GetDay(DateOnly day)
        {
            Reads++;
            return rows;
        }
    }
}
