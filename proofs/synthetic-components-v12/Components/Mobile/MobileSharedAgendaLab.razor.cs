using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Janaki.Proofs.SyntheticComponents.Components.Mobile;

public partial class MobileSharedAgendaLab
{
    [Parameter, EditorRequired] public MobileWorkspaceState State { get; set; } = new();
    [Parameter, EditorRequired] public IMobileSharedAgendaReadModel Model { get; set; } = default!;
    [Parameter] public EventCallback<MobileSharedAppointment> OpenProfile { get; set; }

    private ElementReference _reminderStatus;
    private bool _focusReminder;

    private void ChangeReminder(MobileSharedAppointment candidate, long version, MobileReminderStatus target) =>
        _focusReminder = State.ChangeDailyReminder(candidate, version, target, Model);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_focusReminder)
            return;
        _focusReminder = false;
        await _reminderStatus.FocusAsync();
    }

    private void ChangeStatus(ChangeEventArgs args)
    {
        if (Enum.TryParse<MobileSharedAgendaStatus>(args.Value?.ToString(), out var status))
            State.SetSharedAgendaFilter(status);
    }

    private void ChangeChair(ChangeEventArgs args)
    {
        if (Enum.TryParse<MobileSharedChairFilter>(args.Value?.ToString(), out var chair))
            State.SetSharedChairFilter(chair);
    }

    private void ChangeQuery(ChangeEventArgs args) => State.SetSharedAgendaQuery(args.Value?.ToString());

    private static string ChairLabel(MobileSharedChairFilter chair) => chair switch
    {
        MobileSharedChairFilter.Chair1 => "Chair 1",
        MobileSharedChairFilter.Chair2 => "Chair 2",
        _ => "All chairs"
    };

    private static string StatusLabel(MobileSharedAgendaStatus status) => status == MobileSharedAgendaStatus.CheckedIn
        ? "Checked in" : status.ToString();

    private static string RowTestId(string id) => $"mobile-shared-appt-{id}";

    private static string OpenTestId(string id) => $"mobile-shared-open-{id}";

    private static string TimeLabel(MobileSharedAppointment item) =>
        $"{item.Start.ToString("HH:mm", CultureInfo.InvariantCulture)}-{item.End.ToString("HH:mm", CultureInfo.InvariantCulture)}";
}

