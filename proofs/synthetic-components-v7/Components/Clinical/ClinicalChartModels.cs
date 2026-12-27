namespace Janaki.Proofs.SyntheticComponents.Components.Clinical;

public enum DemoAnnotationCategory
{
    ReviewMarker,
    DocumentPlaceholder,
    IllustrationMarker
}

public sealed record DemoChartSlot(int Number, string Caption);

public sealed record DemoChartDraft(int SlotNumber, DemoAnnotationCategory Category);

public interface IClinicalChartFixture
{
    IReadOnlyList<DemoChartSlot> Slots { get; }
    IReadOnlyList<DemoAnnotationCategory> Categories { get; }
}