using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Janaki.Proofs.SyntheticComponents.Components.Mobile;

public partial class MobileSyncLab
{
    [Parameter, EditorRequired] public MobileWorkspaceState State { get; set; } = new();
    private ElementReference _status, _markerHeading;
    private bool _focusMarker;
    private bool _focusStatus;

    private string StageLabel => State.SyncStage switch
    {
        MobileSyncStage.Offline => "Offline simulation only.",
        MobileSyncStage.Queued => "One fictional marker queued in memory.",
        MobileSyncStage.Conflict => "Conflict requires a review decision.",
        MobileSyncStage.Resolved => OutcomeLabel,
        _ => "No demo simulation started."
    };

    private string OutcomeLabel => State.SyncOutcome switch
    {
        MobileSyncOutcome.NoConflict => "Simulation resolved: no conflict.",
        MobileSyncOutcome.RetainedRemote => "Simulation resolved: retained remote marker.",
        MobileSyncOutcome.RetainedLocal => "Simulation resolved: retained local marker.",
        MobileSyncOutcome.Discarded => "Simulation resolved: discarded marker.",
        _ => "No demo outcome."
    };

    private void StartOffline()
    {
        State.SimulateOffline();
        _focusStatus = true;
    }

    private void Queue()
    {
        State.QueueDemoMarker();
        _focusStatus = true;
    }

    private void ReviewMarker()
    {
        State.ReviewDemoMarker();
        _focusMarker = State.MarkerReviewOpen;
    }

    private void CloseMarkerReview()
    {
        State.CloseDemoMarkerReview();
        _focusStatus = true;
    }

    private void WithdrawMarker()
    {
        State.WithdrawDemoMarker();
        _focusStatus = true;
    }

    private void Reconnect(bool conflict)
    {
        State.SimulateReconnect(conflict);
        _focusStatus = true;
    }

    private void Resolve(MobileSyncOutcome outcome)
    {
        State.ResolveDemoConflict(outcome);
        _focusStatus = true;
    }

    private void Reset()
    {
        State.ResetDemoSync();
        _focusStatus = true;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        var focus = _focusMarker && State.MarkerReviewOpen ? _markerHeading : _status;
        var shouldFocus = (_focusStatus || _focusMarker) && State.CanUsePatientWorkspace;
        _focusStatus = _focusMarker = false;
        if (shouldFocus)
            await focus.FocusAsync();
    }
}

