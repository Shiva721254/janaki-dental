using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Janaki.Proofs.SyntheticComponents.Components.Mobile;

public partial class MobileWorkspacePanel
{
    [Parameter] public IMobileReadModel ReadModel { get; set; } = new FixtureMobileReadModel();
    [Parameter] public IMobileSharedAgendaReadModel? SharedAgenda { get; set; }

    private MobileWorkspaceState State { get; } = new();
    private ElementReference _heading, _patientInput, _treatmentInput, _profileHeading;
    private bool _focusHeading, _focusQuery, _focusProfile;
    private string _patientDraft = "";
    private string _treatmentDraft = "";

    private static IEnumerable<DateOnly> WeekDates =>
        Enumerable.Range(0, 7).Select(MobileWorkspaceState.FirstDay.AddDays);

    private string AccessLabel => State.Access switch
    {
        MobileAccess.ScheduleOnly => "Schedule only",
        MobileAccess.DirectoryCatalogue => "Patients and catalogue",
        MobileAccess.None => "No sections",
        _ => "All sections"
    };

    private string ModeLabel => State.Mode switch
    {
        MobileMode.Ready => "Available demo",
        MobileMode.Loading => "Loading",
        MobileMode.Unavailable => "Unavailable",
        MobileMode.Locked => "Locked / expired",
        _ => "Denied"
    };

    private string BlockedTitle => State.Mode switch
    {
        MobileMode.Loading => "Workspace check in progress",
        MobileMode.Unavailable => "Connection unavailable",
        MobileMode.Locked => "Workspace locked",
        MobileMode.Denied => "Access unavailable",
        _ => "No visible sections"
    };

    private string BlockedMessage => State.Mode switch
    {
        MobileMode.Loading => "Manual preview only. No request is running.",
        MobileMode.Unavailable => "No records are visible. No connection or offline storage has been used.",
        MobileMode.Locked => "No records are visible. Real session expiry and reauthentication remain unimplemented.",
        MobileMode.Denied => "No records are visible. No permissions have been evaluated.",
        _ => "The fictional section-access preview currently displays no workspace sections."
    };

    private static string SectionTestId(MobileSection section) => $"mobile-nav-{section.ToString().ToLowerInvariant()}";

    private string DayLabel(DateOnly day) =>
        $"{day.ToString("dddd, d MMMM", CultureInfo.InvariantCulture)}, {ReadModel.Agenda(day, AppointmentStatus.All).Count} demo appointments";

    private static string TimeLabel(MobileAppointment appointment) =>
        $"{appointment.Start.ToString("HH:mm", CultureInfo.InvariantCulture)}–{appointment.End.ToString("HH:mm", CultureInfo.InvariantCulture)}";

    private void SelectSection(MobileSection section)
    {
        if (State.ProfileFromSchedule && section != State.Section)
            _patientDraft = "";
        State.Select(section);
        _focusHeading = true;
    }

    private void SelectDay(DateOnly day) => State.SelectDay(day);
    private void PreviousDay() => SelectDay(State.Day.AddDays(-1));
    private void NextDay() => SelectDay(State.Day.AddDays(1));
    private void DemoToday() => SelectDay(MobileWorkspaceState.DemoDay);

    private void ChangeAccess(ChangeEventArgs args)
    {
        if (!Enum.TryParse<MobileAccess>(args.Value?.ToString(), out var access))
            return;
        State.SetAccess(access);
        ResetDrafts();
    }

    private void ChangeMode(ChangeEventArgs args)
    {
        if (!Enum.TryParse<MobileMode>(args.Value?.ToString(), out var mode))
            return;
        State.SetMode(mode);
        ResetDrafts();
    }

    private void ChangeAgendaFilter(ChangeEventArgs args)
    {
        if (Enum.TryParse<AppointmentStatus>(args.Value?.ToString(), out var status))
            State.SetAgendaFilter(status);
    }

    private void ChangePatientFilter(ChangeEventArgs args)
    {
        if (!Enum.TryParse<PatientStatus>(args.Value?.ToString(), out var status))
            return;
        if (State.ProfileFromSchedule)
            _patientDraft = "";
        State.SetPatientFilter(status);
    }

    private static string ScheduleProfileTestId(MobileAppointment appointment) =>
        $"mobile-schedule-patient-{appointment.Patient.Id}-{appointment.Start.ToString("HHmm", CultureInfo.InvariantCulture)}";

    private void OpenScheduledPatient(MobileAppointment appointment)
    {
        if (!State.OpenScheduledPatient(appointment.Patient.Id, appointment.Start, ReadModel))
            return;
        _patientDraft = State.PatientQuery;
        _focusHeading = false;
        _focusProfile = true;
    }

    private void OpenSharedScheduledPatient(MobileSharedAppointment appointment)
    {
        if (SharedAgenda is null || !State.OpenSharedScheduledPatient(appointment, SharedAgenda, ReadModel))
            return;
        _patientDraft = State.PatientQuery;
        _focusHeading = false;
        _focusProfile = true;
    }

    private void ReturnToSchedule()
    {
        if (!State.ReturnToSchedule())
            return;
        _patientDraft = "";
        _focusProfile = false;
        _focusHeading = true;
    }

    private static string PatientOpenTestId(string id) => $"mobile-patient-open-{id}";

    private void OpenPatient(string id)
    {
        State.OpenPatient(id, ReadModel.FindPatients(State.PatientQuery, State.PatientFilter));
        _focusProfile = State.SelectedPatientId is not null;
    }

    private void ClosePatient()
    {
        State.DismissPatient();
        _patientDraft = State.PatientQuery;
        _focusProfile = false;
        _focusQuery = true;
    }

    private void SubmitPatientSearch() => State.SearchPatients(_patientDraft);
    private void SubmitTreatmentSearch() => State.SearchTreatments(_treatmentDraft);

    private void ClearPatientSearch()
    {
        _patientDraft = "";
        State.ClearPatientSearch();
        _focusQuery = true;
    }

    private void ClearTreatmentSearch()
    {
        _treatmentDraft = "";
        State.SearchTreatments("");
        _focusQuery = true;
    }

    private void ResetPreview()
    {
        State.Reset();
        ResetDrafts();
    }

    private void ResetDrafts()
    {
        _patientDraft = "";
        _treatmentDraft = "";
        _focusHeading = true;
        _focusQuery = false;
        _focusProfile = false;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        var target = PendingFocus();
        _focusHeading = _focusQuery = _focusProfile = false;
        if (target is { } reference)
            await reference.FocusAsync();
    }

    private ElementReference? PendingFocus()
    {
        if (_focusHeading)
            return _heading;
        if (_focusProfile && State.CanUsePatientWorkspace && State.SelectedPatientId is not null)
            return _profileHeading;
        return _focusQuery && State.IsAvailable ? QueryReference() : null;
    }

    private ElementReference QueryReference() => State.Section == MobileSection.Patients ? _patientInput : _treatmentInput;
}

