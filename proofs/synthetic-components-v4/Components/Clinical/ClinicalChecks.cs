namespace Janaki.Proofs.SyntheticComponents.Components.Clinical;

public static class ClinicalChecks
{
    public static int Run() => CheckFixture() + CheckInitial() + CheckValidDraft()
        + CheckBoundaries() + CheckChangeInvalidation() + CheckReset() + CheckIndependence();

    private static int CheckFixture()
    {
        IClinicalChartFixture fixture = new FixtureClinicalChart();
        return Check(fixture.Slots.Count == 28, "28 fictional illustration slots")
            + Check(fixture.Slots.Select(slot => slot.Number).SequenceEqual(Enumerable.Range(1, 28)), "unique ordered numbering")
            + Check(fixture.Categories.Count == 3, "fixed non-clinical marker options");
    }

    private static int CheckInitial()
    {
        var state = NewState();
        return Check(!state.CanPreview, "initial preview disabled")
            + Check(!state.TryPreview(), "empty draft rejected")
            + Check(state.Draft is null, "nothing initially staged");
    }

    private static int CheckValidDraft()
    {
        var state = NewState();
        var count = Check(state.TrySelect(1), "first illustration slot selected")
            + Check(state.TrySetCategory(DemoAnnotationCategory.ReviewMarker), "fixed category accepted")
            + Check(state.CanPreview, "valid draft can be previewed")
            + Check(state.TryPreview(), "preview succeeds");
        return count + Check(state.Draft == new DemoChartDraft(1, DemoAnnotationCategory.ReviewMarker), "correct demo draft");
    }

    private static int CheckBoundaries()
    {
        var state = ReadyState();
        var draft = state.Draft;
        return Check(!state.TrySelect(0) && !state.TrySelect(29), "out-of-range selection rejected")
            + Check(!state.TrySetCategory((DemoAnnotationCategory)999), "undefined category rejected")
            + Check(state.Draft == draft && state.SelectedSlot == 1, "invalid operations leave state intact");
    }

    private static int CheckChangeInvalidation()
    {
        var state = ReadyState();
        var count = Check(state.TrySelect(28) && state.Draft is null, "slot change invalidates staged preview");
        count += Check(state.TryPreview(), "new selection previews");
        count += Check(state.TrySetCategory(DemoAnnotationCategory.DocumentPlaceholder) && state.Draft is null, "marker change invalidates preview");
        state.ClearCategory();
        return count + Check(!state.CanPreview && !state.TryPreview(), "cleared category prevents preview");
    }

    private static int CheckReset()
    {
        var state = ReadyState();
        state.Reset();
        return Check(state.SelectedSlot is null && state.Category is null, "reset clears input")
            + Check(state.Draft is null && !state.CanPreview, "reset clears staged preview");
    }

    private static int CheckIndependence()
    {
        var first = ReadyState();
        var second = NewState();
        return Check(first.Draft is not null && second.Draft is null, "workspace instances have independent in-memory state");
    }

    private static ClinicalChartState NewState() => new(new FixtureClinicalChart());

    private static ClinicalChartState ReadyState()
    {
        var state = NewState();
        state.TrySelect(1);
        state.TrySetCategory(DemoAnnotationCategory.ReviewMarker);
        state.TryPreview();
        return state;
    }

    private static int Check(bool condition, string description)
    {
        if (!condition)
            throw new InvalidOperationException($"Clinical synthetic check failed: {description}");
        return 1;
    }
}