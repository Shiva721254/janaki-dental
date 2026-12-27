using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Janaki.Proofs.SyntheticComponents.Components.Mobile;

public partial class MobileDailyWorkflowLab
{
    [Parameter, EditorRequired] public MobileWorkspaceState State { get; set; } = new();
    private ElementReference _summary;
    private bool _focusSummary;

    private string Summary => $"{Count(MobileTaskStatus.Pending)} pending, {Count(MobileTaskStatus.Completed)} completed, "
        + $"{Count(MobileTaskStatus.Missed)} missed, {Count(MobileTaskStatus.AcknowledgedMissed)} acknowledged missed";

    private int Count(MobileTaskStatus status) => State.DailyTasks.Count(task => task.Status == status);

    private static string TestId(string action, string id) => $"mobile-task-{action}-{id}";

    private static string StatusLabel(MobileTaskStatus status) => status == MobileTaskStatus.AcknowledgedMissed
        ? "Acknowledged missed" : status.ToString();

    private void Change(string id, MobileTaskStatus status)
    {
        State.ChangeDailyTask(id, status);
        _focusSummary = true;
    }

    private void Reset()
    {
        State.ResetDailyTasks();
        _focusSummary = true;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_focusSummary || !State.CanUseDailyWorkflow)
            return;
        _focusSummary = false;
        await _summary.FocusAsync();
    }
}
