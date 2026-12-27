namespace Janaki.Proofs.SyntheticComponents.Components.Mobile;

public enum MobileSyncStage { Idle, Offline, Queued, Conflict, Resolved }

public enum MobileSyncOutcome { None, NoConflict, RetainedRemote, RetainedLocal, Discarded }

public interface IMobileSyncSimulation
{
    MobileSyncStage Stage { get; }
    MobileSyncOutcome Outcome { get; }
    bool MarkerReviewOpen { get; }
    void StartOffline();
    void QueueMarker();
    void ReviewMarker();
    void CloseMarkerReview();
    void WithdrawMarker();
    void Reconnect(bool conflict);
    void Resolve(MobileSyncOutcome outcome);
    void Reset();
}

/// <summary>Fixed in-memory state-machine example. It does not read or write records.</summary>
public sealed class MobileSyncSimulation : IMobileSyncSimulation
{
    public MobileSyncStage Stage { get; private set; }
    public MobileSyncOutcome Outcome { get; private set; }
    public bool MarkerReviewOpen { get; private set; }

    public void StartOffline()
    {
        if (Stage == MobileSyncStage.Idle)
            Stage = MobileSyncStage.Offline;
    }

    public void QueueMarker()
    {
        if (Stage == MobileSyncStage.Offline)
            Stage = MobileSyncStage.Queued;
    }

    public void ReviewMarker()
    {
        if (Stage == MobileSyncStage.Queued)
            MarkerReviewOpen = true;
    }

    public void CloseMarkerReview() => MarkerReviewOpen = false;

    public void WithdrawMarker()
    {
        if (Stage != MobileSyncStage.Queued || !MarkerReviewOpen)
            return;
        CloseMarkerReview();
        Stage = MobileSyncStage.Offline;
    }

    public void Reconnect(bool conflict)
    {
        if (Stage != MobileSyncStage.Queued)
            return;
        CloseMarkerReview();
        Stage = conflict ? MobileSyncStage.Conflict : MobileSyncStage.Resolved;
        Outcome = conflict ? MobileSyncOutcome.None : MobileSyncOutcome.NoConflict;
    }

    public void Resolve(MobileSyncOutcome outcome)
    {
        if (Stage != MobileSyncStage.Conflict || !IsResolution(outcome))
            return;
        Outcome = outcome;
        Stage = MobileSyncStage.Resolved;
    }

    private static bool IsResolution(MobileSyncOutcome outcome) =>
        outcome is MobileSyncOutcome.RetainedRemote or MobileSyncOutcome.RetainedLocal or MobileSyncOutcome.Discarded;

    public void Reset()
    {
        CloseMarkerReview();
        Stage = MobileSyncStage.Idle;
        Outcome = MobileSyncOutcome.None;
    }
}
