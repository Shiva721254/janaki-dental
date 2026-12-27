namespace Janaki.Proofs.SyntheticComponents.Components.Mobile;

public sealed class MobileWorkspaceState
{
    public static DateOnly DemoDay { get; } = new(2026, 12, 27);
    public static DateOnly FirstDay { get; } = new(2026, 12, 25);
    public static DateOnly LastDay { get; } = new(2026, 12, 31);

    public MobileSection Section { get; private set; } = MobileSection.Schedule;
    public MobileAccess Access { get; private set; } = MobileAccess.All;
    public MobileMode Mode { get; private set; } = MobileMode.Ready;
    public DateOnly Day { get; private set; } = DemoDay;
    public bool WeekExpanded { get; private set; }
    public AppointmentStatus AgendaFilter { get; private set; }
    public PatientStatus PatientFilter { get; private set; }
    public string PatientQuery { get; private set; } = "";
    public string TreatmentQuery { get; private set; } = "";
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
        if (CanView(section))
            Section = section;
    }

    public void SelectDay(DateOnly day)
    {
        if (CanView(MobileSection.Schedule) && day >= FirstDay && day <= LastDay)
            Day = day;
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

    public void SearchPatients(string query)
    {
        if (CanView(MobileSection.Patients))
            PatientQuery = query.Trim();
    }

    public void SetPatientFilter(PatientStatus status)
    {
        if (CanView(MobileSection.Patients))
            PatientFilter = status;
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
    }

    private void ClearQueries()
    {
        ClearPatientSearch();
        TreatmentQuery = "";
    }

    private void ResetAgenda()
    {
        Day = DemoDay;
        WeekExpanded = false;
        AgendaFilter = AppointmentStatus.All;
    }
}
