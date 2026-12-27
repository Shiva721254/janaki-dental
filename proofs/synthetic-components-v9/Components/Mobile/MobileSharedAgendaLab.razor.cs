using System.Globalization;
using Microsoft.AspNetCore.Components;

namespace Janaki.Proofs.SyntheticComponents.Components.Mobile;

public partial class MobileSharedAgendaLab
{
    [Parameter, EditorRequired] public MobileWorkspaceState State { get; set; } = new();
    [Parameter, EditorRequired] public IMobileSharedAgendaReadModel Model { get; set; } = default!;
    [Parameter] public EventCallback<MobileSharedAppointment> OpenProfile { get; set; }

    private void ChangeStatus(ChangeEventArgs args)
    {
        if (Enum.TryParse<MobileSharedAgendaStatus>(args.Value?.ToString(), out var status))
            State.SetSharedAgendaFilter(status);
    }

    private static string StatusLabel(MobileSharedAgendaStatus status) => status == MobileSharedAgendaStatus.CheckedIn
        ? "Checked in" : status.ToString();

    private static string RowTestId(string id) => $"mobile-shared-appt-{id}";

    private static string OpenTestId(string id) => $"mobile-shared-open-{id}";

    private static string TimeLabel(MobileSharedAppointment item) =>
        $"{item.Start.ToString("HH:mm", CultureInfo.InvariantCulture)}-{item.End.ToString("HH:mm", CultureInfo.InvariantCulture)}";
}
