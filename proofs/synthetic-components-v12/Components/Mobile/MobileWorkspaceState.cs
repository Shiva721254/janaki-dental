namespace Janaki.Proofs.SyntheticComponents.Components.Mobile;

public sealed class MobileWorkspaceState
{
    private readonly IMobileSyncSimulation _sync;
    private readonly IMobileDailyWorkflowSimulation _daily;
    private readonly IMobileDailyAgendaReview _agendaReview;

    public MobileWorkspaceState() : this(new MobileSyncSimulation()) { }

    public MobileWorkspaceState(IMobileSyncSimulation sync) : this(sync, new MobileDailyWorkflowSimulation()) { }

    public MobileWorkspaceState(IMobileSyncSimulation sync, IMobileDailyWorkflowSimulation daily) : this(sync, daily, new MobileDailyAgendaReview()) { }

    public MobileWorkspaceState(IMobileSyncSimulation sync, IMobileDailyWorkflowSimulation daily, IMobileDailyAgendaReview agendaReview)
    {
        ArgumentNullException.ThrowIfNull(sync);
        _sync = sync;
        ArgumentNullException.ThrowIfNull(daily);
        _daily = daily;
        ArgumentNullException.ThrowIfNull(agendaReview);
        _agendaReview = agendaReview;
    }

    public const int SharedAgendaQueryLimit = 64;

    public static DateOnly DemoDay { get; } = new(2026, 12, 27);
    public static DateOnly FirstDay { get; } = new(2026, 12, 25);
    public static DateOnly LastDay { get; } = new(2026, 12, 31);

    public MobileSection Section { get; private set; } = MobileSection.Schedule;
    public MobileAccess Access { get; private set; } = MobileAccess.All;
    public MobileMode Mode { get; private set; } = MobileMode.Ready;
    public DateOnly Day { get; private set; } = DemoDay;
    public bool WeekExpanded { get; private set; }
    public AppointmentStatus AgendaFilter { get; private set; }
    public MobileSharedAgendaStatus SharedAgendaFilter { get; private set; }
    public MobileSharedChairFilter SharedChairFilter { get; private set; }
    public string SharedAgendaQuery { get; private set; } = "";
    public PatientStatus PatientFilter { get; private set; }
    public string PatientQuery { get; private set; } = "";
    public string TreatmentQuery { get; private set; } = "";
    public string? SelectedPatientId { get; private set; }
    public bool ProfileFromSchedule { get; private set; }
    public string? SharedProfileAppointmentId { get; private set; }
    public bool CanUseDailyWorkflow => Section == MobileSection.Schedule && CanView(MobileSection.Schedule);
    public bool CanOpenScheduleProfile => CanUseDailyWorkflow && CanView(MobileSection.Patients);
    public IReadOnlyList<MobileDailyTask> DailyTasks => CanUseDailyWorkflow ? _daily.Tasks : [];
    public bool CanUsePatientWorkspace => Section == MobileSection.Patients && CanView(MobileSection.Patients);
    public MobileSyncStage SyncStage => _sync.Stage;
    public MobileSyncOutcome SyncOutcome => _sync.Outcome;
    public bool MarkerReviewOpen => CanUsePatientWorkspace && _sync.MarkerReviewOpen;
    public bool IsAvailable => Mode == MobileMode.Ready && Access != MobileAccess.None;

    public bool CanView(MobileSection section) => IsAvailable && (Access switch
    {
        MobileAccess.All => Enum.IsDefined(section),
        MobileAccess.ScheduleOnly => section == MobileSection.Schedule,
        MobileAccess.DirectoryCatalogue => section is MobileSection.Patients or MobileSection.Catalogue,
        _ => false
    });

    public void SetAccess(MobileAccess access)
    {
        Access = Enum.IsDefined(access) ? access : MobileAccess.None;
        Section = Access == MobileAccess.DirectoryCatalogue ? MobileSection.Patients : MobileSection.Schedule;
        ClearQueries();
        ResetAgenda();
    }

    public void SetMode(MobileMode mode)
    {
        Mode = Enum.IsDefined(mode) ? mode : MobileMode.Denied;
        ClearQueries();
        ResetAgenda();
    }

    public void Reset()
    {
        SetAccess(MobileAccess.All);
        SetMode(MobileMode.Ready);
    }

    public void Select(MobileSection section)
    {
        if (!CanView(section) || Section == section)
            return;
        if (ProfileFromSchedule)
            ClearPatientSearch();
        ClearPatientWorkspace();
        _daily.Reset();
        ResetSharedAgenda();
        Section = section;
    }

    public void SelectDay(DateOnly day)
    {
        if (!CanView(MobileSection.Schedule) || day < FirstDay || day > LastDay || Day == day)
            return;
        Day = day;
        _daily.Reset();
        ResetSharedAgenda();
    }

    public void ToggleWeek()
    {
        if (CanView(MobileSection.Schedule))
            WeekExpanded = !WeekExpanded;
    }

    public void SetAgendaFilter(AppointmentStatus status)
    {
        if (CanView(MobileSection.Schedule))
            AgendaFilter = status;
    }

    public void SetSharedAgendaFilter(MobileSharedAgendaStatus status)
    {
        if (!CanUseDailyWorkflow || !Enum.IsDefined(status) || SharedAgendaFilter == status)
            return;
        SharedAgendaFilter = status;
        _agendaReview.Reset();
    }

    public void SetSharedChairFilter(MobileSharedChairFilter chair)
    {
        if (!CanUseDailyWorkflow || !Enum.IsDefined(chair) || SharedChairFilter == chair)
            return;
        SharedChairFilter = chair;
        _agendaReview.Reset();
    }

    public void SetSharedAgendaQuery(string? query)
    {
        var text = query ?? "";
        if (!CanUseDailyWorkflow || text.Length > SharedAgendaQueryLimit)
            return;
        var changed = !string.Equals(SharedAgendaQuery.Trim(), text.Trim(), StringComparison.OrdinalIgnoreCase);
        SharedAgendaQuery = text;
        if (changed)
            _agendaReview.Reset();
    }

    public MobileSharedAgendaView SharedAgenda(IMobileSharedAgendaReadModel model)
    {
        if (!CanUseDailyWorkflow)
            return MobileSharedAgendaView.Empty;
        var rows = ReadSharedDay(model);
        var visible = rows.Where(MatchesSharedFilters).ToArray();
        return new(rows.Length, visible) { Dashboard = _agendaReview.Project(rows, visible) };
    }

    private bool MatchesSharedFilters(MobileSharedAppointment item) =>
        (SharedAgendaFilter == MobileSharedAgendaStatus.All || item.Status == SharedAgendaFilter) &&
        (SharedChairFilter == MobileSharedChairFilter.All || (int)SharedChairFilter == item.Chair) && MatchesSharedQuery(item);

    private bool MatchesSharedQuery(MobileSharedAppointment item)
    {
        var query = SharedAgendaQuery.Trim();
        return item.Id.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            item.PatientId.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            item.PatientName.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    public bool ChangeDailyReminder(MobileSharedAppointment candidate, long version, MobileReminderStatus target, IMobileSharedAgendaReadModel model)
    {
        if (!CanUseDailyWorkflow || candidate.Day != Day)
            return false;
        var dashboard = SharedAgenda(model).Dashboard;
        return dashboard.Next == candidate && dashboard.Version == version && _agendaReview.Change(candidate, version, target);
    }

    private MobileSharedAppointment[] ReadSharedDay(IMobileSharedAgendaReadModel model) =>
        model.GetDay(Day).Where(item => item.Day == Day).GroupBy(item => item.Id, StringComparer.Ordinal)
            .Where(group => group.Count() == 1).Select(group => group.Single()).Where(ValidSharedRow)
            .OrderBy(item => item.Start).ThenBy(item => item.Id, StringComparer.Ordinal).ToArray();

    private static bool ValidSharedRow(MobileSharedAppointment row) =>
        !string.IsNullOrWhiteSpace(row.Id) && row.End > row.Start && row.Chair is 1 or 2 &&
        !string.IsNullOrWhiteSpace(row.PatientId) && !string.IsNullOrWhiteSpace(row.PatientName) &&
        row.Status is MobileSharedAgendaStatus.Scheduled or MobileSharedAgendaStatus.CheckedIn or MobileSharedAgendaStatus.Completed or MobileSharedAgendaStatus.Cancelled;

    private void ResetSharedAgenda()
    {
        SharedAgendaFilter = MobileSharedAgendaStatus.All;
        SharedChairFilter = MobileSharedChairFilter.All;
        SharedAgendaQuery = "";
        _agendaReview.Reset();
    }

    public void SearchPatients(string query)
    {
        if (CanView(MobileSection.Patients))
        {
            PatientQuery = query.Trim();
            ClosePatient();
        }
    }

    public void SetPatientFilter(PatientStatus status)
    {
        if (CanView(MobileSection.Patients))
        {
            if (ProfileFromSchedule)
                PatientQuery = "";
            PatientFilter = status;
            ClosePatient();
        }
    }

    public void SearchTreatments(string query)
    {
        if (CanView(MobileSection.Catalogue))
            TreatmentQuery = query.Trim();
    }

    public void ClearPatientSearch()
    {
        PatientQuery = "";
        PatientFilter = PatientStatus.All;
        ClosePatient();
    }

    private void ClearQueries()
    {
        ClearPatientSearch();
        ClearPatientWorkspace();
        TreatmentQuery = "";
    }

    private void ResetAgenda()
    {
        Day = DemoDay;
        WeekExpanded = false;
        AgendaFilter = AppointmentStatus.All;
        _daily.Reset();
        ResetSharedAgenda();
    }

    public void OpenPatient(string id, IReadOnlyList<MobilePatient> visible)
    {
        ProfileFromSchedule = false;
        SharedProfileAppointmentId = null;
        SelectedPatientId = CanUsePatientWorkspace && visible.Any(patient => patient.Id == id)
            ? id : null;
    }

    public MobilePatient? SelectedPatient(IReadOnlyList<MobilePatient> visible) =>
        CanUsePatientWorkspace ? visible.FirstOrDefault(patient => patient.Id == SelectedPatientId) : null;

    public void ClosePatient()
    {
        SelectedPatientId = null;
        ProfileFromSchedule = false;
        SharedProfileAppointmentId = null;
    }

    public void DismissPatient()
    {
        if (ProfileFromSchedule)
            ClearPatientSearch();
        else
            ClosePatient();
    }
    public bool CanOpenSharedProfile(MobileSharedAppointment candidate) => CanOpenScheduleProfile && candidate.Day == Day
        && candidate.Status is MobileSharedAgendaStatus.Scheduled or MobileSharedAgendaStatus.CheckedIn or MobileSharedAgendaStatus.Completed
        && ValidSharedRow(candidate) && MatchesSharedFilters(candidate);

    public bool OpenSharedScheduledPatient(MobileSharedAppointment candidate, IMobileSharedAgendaReadModel agenda, IMobileReadModel directory)
    {
        if (!CanOpenSharedProfile(candidate) || !HasExactSharedRow(candidate, agenda))
            return false;
        var matches = directory.FindPatients(candidate.PatientId, PatientStatus.All).Where(patient => patient.Id == candidate.PatientId).Take(2).ToArray();
        if (matches.Length != 1 || matches[0].Name != candidate.PatientName)
            return false;
        NavigateToScheduledPatient(candidate.PatientId, matches);
        SharedProfileAppointmentId = candidate.Id;
        return true;
    }

    private bool HasExactSharedRow(MobileSharedAppointment candidate, IMobileSharedAgendaReadModel agenda)
    {
        var matches = ReadSharedDay(agenda).Where(item => item.Id == candidate.Id).Take(2).ToArray();
        return matches.Length == 1 && matches[0] == candidate;
    }

    public bool OpenScheduledPatient(string id, TimeOnly start, IMobileReadModel model)
    {
        if (!CanOpenScheduleProfile || !HasScheduledPatient(id, start, model))
            return false;
        var patients = model.FindPatients(id, PatientStatus.All);
        if (!patients.Any(patient => patient.Id == id))
            return false;
        NavigateToScheduledPatient(id, patients);
        return true;
    }

    private bool HasScheduledPatient(string id, TimeOnly start, IMobileReadModel model) =>
        model.Agenda(Day, AgendaFilter).Any(item => item.Day == Day && item.Start == start && item.Patient.Id == id
            && (AgendaFilter == AppointmentStatus.All || item.Status == AgendaFilter));

    private void NavigateToScheduledPatient(string id, IReadOnlyList<MobilePatient> patients)
    {
        Select(MobileSection.Patients);
        PatientFilter = PatientStatus.All;
        SearchPatients(id);
        OpenPatient(id, patients);
        ProfileFromSchedule = true;
    }

    public bool ReturnToSchedule()
    {
        if (!CanUsePatientWorkspace || !ProfileFromSchedule || !CanView(MobileSection.Schedule))
            return false;
        Select(MobileSection.Schedule);
        return true;
    }

    public void ChangeDailyTask(string id, MobileTaskStatus status)
    {
        if (CanUseDailyWorkflow)
            _daily.Change(id, status);
    }

    public void ResetDailyTasks()
    {
        if (CanUseDailyWorkflow)
            _daily.Reset();
    }

    public void SimulateOffline()
    {
        if (CanUsePatientWorkspace)
            _sync.StartOffline();
    }

    public void QueueDemoMarker()
    {
        if (CanUsePatientWorkspace)
            _sync.QueueMarker();
    }

    public void ReviewDemoMarker()
    {
        if (CanUsePatientWorkspace)
            _sync.ReviewMarker();
    }

    public void CloseDemoMarkerReview()
    {
        if (CanUsePatientWorkspace)
            _sync.CloseMarkerReview();
    }

    public void WithdrawDemoMarker()
    {
        if (CanUsePatientWorkspace)
            _sync.WithdrawMarker();
    }

    public void SimulateReconnect(bool conflict)
    {
        if (CanUsePatientWorkspace)
            _sync.Reconnect(conflict);
    }

    public void ResolveDemoConflict(MobileSyncOutcome outcome)
    {
        if (CanUsePatientWorkspace)
            _sync.Resolve(outcome);
    }

    public void ResetDemoSync() => _sync.Reset();

    private void ClearPatientWorkspace()
    {
        ClosePatient();
        ResetDemoSync();
    }
}




