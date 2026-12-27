using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Janaki.Proofs.SyntheticComponents.Components.Billing;

public partial class BillingWorkspacePanel
{
    [Parameter] public IBillingDraftService DraftService { get; set; } =
        new BillingDraftService(new BillingFixtureCatalogue(), new InMemoryBillingDraftRepository());

    private string selectedCode = "T01";
    private int quantity = 1;
    private string feedback = "Draft is in memory only. Reload clears demo changes.";
    private BillingDraftView? preview;
    private ElementReference previewHeading;
    private ElementReference reviewButton;
    private bool focusPreview;
    private bool focusReview;

    protected override void OnParametersSet()
    {
        ClearPreview();
    }

    private void Add()
    {
        var issue = DraftService.Add(selectedCode, quantity);
        UpdateFeedback(issue, "Fictional draft item added.");
    }

    private void Remove(string code) => UpdateFeedback(DraftService.Remove(code), "Fictional draft item removed.");

    private void Reset()
    {
        DraftService.Reset();
        UpdateFeedback(BillingDraftIssue.None, "Fictional draft reset.");
    }

    private void Review()
    {
        var draft = DraftService.View();
        if (draft.Lines.Count == 0) return;
        preview = draft;
        feedback = "Fictional draft review opened. No invoice has been issued.";
        focusPreview = true;
        focusReview = false;
    }

    private void ClosePreview()
    {
        ClearPreview();
        focusReview = true;
        feedback = "Fictional review closed.";
    }

    private void UpdateFeedback(BillingDraftIssue issue, string success)
    {
        if (issue == BillingDraftIssue.None) ClearPreview();
        feedback = issue == BillingDraftIssue.None ? success : IssueLabel(issue);
    }

    private void ClearPreview()
    {
        preview = null;
        focusPreview = false;
        focusReview = false;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focusPreview) await previewHeading.FocusAsync();
        if (focusReview) await reviewButton.FocusAsync();
        focusPreview = false;
        focusReview = false;
    }

    private static string FormatNpr(decimal amount) =>
        $"NPR {amount.ToString("N2", CultureInfo.InvariantCulture)}";

    private static string IssueLabel(BillingDraftIssue issue) => issue switch
    {
        BillingDraftIssue.UnknownItem => "Choose an item from the fictional catalogue.",
        BillingDraftIssue.InvalidQuantity => "Choose a quantity between 1 and 10.",
        BillingDraftIssue.QuantityLimit => "The total quantity of this item would exceed 10.",
        BillingDraftIssue.LineNotFound => "The fictional line was not found.",
        _ => "No change was made."
    };
}