using System.Globalization;
using Janaki.Public.Web.Application;
using Janaki.Public.Web.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Janaki.Public.Web.Pages;

[RequestSizeLimit(4096)]
[RequestFormLimits(ValueCountLimit = 8, ValueLengthLimit = 1024)]
public sealed class RequestModel(IPublicRequestService service) : PageModel
{
    [BindProperty] public Guid RequestId { get; set; }
    [BindProperty] public string? Treatment { get; set; }
    [BindProperty] public string? PreferredDate { get; set; }
    [BindProperty] public string? Contact { get; set; }
    [BindProperty] public string? OnBehalf { get; set; }
    public bool IsAvailable => service.IsAvailable;
    public RequestOutcome? Outcome { get; private set; }
    public bool IsReview { get; private set; }

    public void OnGet() => RequestId = Guid.NewGuid();

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        Outcome = ModelState.IsValid
            ? await service.SubmitAsync(RequestId, Treatment, PreferredDate, Contact, OnBehalf, cancellationToken)
            : RequestOutcome.Invalid;
        RemoveUntrustedValues();
        return Page();
    }

    public IActionResult OnPostReview()
    {
        var bindingValid = ModelState.IsValid;
        RemoveUntrustedValues();
        IsReview = bindingValid && RequestId != Guid.Empty && Treatment is not null
            && PreferredDate is not null && Contact is not null && OnBehalf is not null;
        if (!IsReview) Outcome = RequestOutcome.Invalid;
        return Page();
    }

    private void RemoveUntrustedValues()
    {
        ModelState.Clear();
        if (Treatment is not ("exam-demo" or "cleaning-demo")) Treatment = null;
        if (Contact is not ("0000000000" or "0000000001")) Contact = null;
        if (OnBehalf is not ("self" or "other")) OnBehalf = null;
        if (PreferredDate?.Length != 10 || !DateOnly.TryParseExact(PreferredDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            || date.Year is < 2026 or > 2099)
            PreferredDate = null;
    }
}
