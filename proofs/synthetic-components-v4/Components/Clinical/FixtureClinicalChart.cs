namespace Janaki.Proofs.SyntheticComponents.Components.Clinical;

public sealed class FixtureClinicalChart : IClinicalChartFixture
{
    public IReadOnlyList<DemoChartSlot> Slots { get; } = Array.AsReadOnly(
        Enumerable.Range(1, 28).Select(number => new DemoChartSlot(number, $"Slot {number:00}")).ToArray());

    public IReadOnlyList<DemoAnnotationCategory> Categories { get; } = Array.AsReadOnly(
        Enum.GetValues<DemoAnnotationCategory>());
}