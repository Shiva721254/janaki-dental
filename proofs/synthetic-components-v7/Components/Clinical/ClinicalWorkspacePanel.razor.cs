using Microsoft.AspNetCore.Components;

namespace Janaki.Proofs.SyntheticComponents.Components.Clinical;

public partial class ClinicalWorkspacePanel
{
    private ClinicalChartState State { get; } = new(new FixtureClinicalChart());
    private string CategoryValue => State.Category?.ToString() ?? string.Empty;
    private string SelectionLabel => State.SelectedSlot is int number ? $"Selected visual slot {number:00}" : "No visual slot selected";

    private void SelectSlot(int number) => State.TrySelect(number);

    private void SelectCategory(ChangeEventArgs args)
    {
        if (args.Value is not string value)
            return;
        if (value.Length == 0)
            State.ClearCategory();
        else if (Enum.TryParse<DemoAnnotationCategory>(value, out var category))
            State.TrySetCategory(category);
    }

    private void Preview() => State.TryPreview();
    private void Reset() => State.Reset();

    private static string CategoryLabel(DemoAnnotationCategory category) => category switch
    {
        DemoAnnotationCategory.ReviewMarker => "Review marker",
        DemoAnnotationCategory.DocumentPlaceholder => "Document placeholder",
        DemoAnnotationCategory.IllustrationMarker => "Illustration marker",
        _ => "Unavailable marker"
    };
}