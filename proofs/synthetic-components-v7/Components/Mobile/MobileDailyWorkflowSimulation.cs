namespace Janaki.Proofs.SyntheticComponents.Components.Mobile;

public enum MobileTaskStatus { Pending, Completed, Missed, AcknowledgedMissed }

public sealed record MobileDailyTask(string Id, string Label, MobileTaskStatus Status);

public interface IMobileDailyWorkflowSimulation
{
    IReadOnlyList<MobileDailyTask> Tasks { get; }
    void Change(string id, MobileTaskStatus status);
    void Reset();
}

/// <summary>Fixed, nonclinical review markers. No real tasks, clock or persistent data.</summary>
public sealed class MobileDailyWorkflowSimulation : IMobileDailyWorkflowSimulation
{
    private static readonly MobileDailyTask[] Fixtures =
    [
        new("opening", "Opening checklist review", MobileTaskStatus.Pending),
        new("agenda", "Fictional agenda review", MobileTaskStatus.Pending),
        new("closing", "Closing checklist review", MobileTaskStatus.Pending)
    ];

    private readonly Dictionary<string, MobileTaskStatus> _changes = new(StringComparer.Ordinal);

    public IReadOnlyList<MobileDailyTask> Tasks => Fixtures.Select(Project).ToArray();

    private MobileDailyTask Project(MobileDailyTask task) =>
        task with { Status = _changes.GetValueOrDefault(task.Id) };

    public void Change(string id, MobileTaskStatus status)
    {
        var task = Tasks.FirstOrDefault(item => item.Id == id);
        if (task is not null && CanChange(task.Status, status))
            _changes[id] = status;
    }

    private static bool CanChange(MobileTaskStatus current, MobileTaskStatus target) =>
        (current == MobileTaskStatus.Pending && target is MobileTaskStatus.Completed or MobileTaskStatus.Missed)
        || (current == MobileTaskStatus.Missed && target == MobileTaskStatus.AcknowledgedMissed);

    public void Reset() => _changes.Clear();
}
