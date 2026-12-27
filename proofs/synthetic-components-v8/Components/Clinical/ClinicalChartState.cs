namespace Janaki.Proofs.SyntheticComponents.Components.Clinical;

public sealed class ClinicalChartState(IClinicalChartFixture fixture)
{
    public IReadOnlyList<DemoChartSlot> Slots => fixture.Slots;
    public IReadOnlyList<DemoAnnotationCategory> Categories => fixture.Categories;
    public int? SelectedSlot { get; private set; }
    public DemoAnnotationCategory? Category { get; private set; }
    public DemoChartDraft? Draft { get; private set; }
    public bool CanPreview => SelectedSlot.HasValue && Category.HasValue;

    public bool TrySelect(int number)
    {
        if (!Slots.Any(slot => slot.Number == number))
            return false;
        SelectedSlot = number;
        Draft = null;
        return true;
    }

    public bool TrySetCategory(DemoAnnotationCategory category)
    {
        if (!Categories.Contains(category))
            return false;
        Category = category;
        Draft = null;
        return true;
    }

    public void ClearCategory()
    {
        Category = null;
        Draft = null;
    }

    public bool TryPreview()
    {
        if (SelectedSlot is not int number || Category is not DemoAnnotationCategory category)
            return false;
        Draft = new DemoChartDraft(number, category);
        return true;
    }

    public void Reset()
    {
        SelectedSlot = null;
        ClearCategory();
    }
}