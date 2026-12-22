using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Janaki.Public.Web.Pages;

public sealed class IndexModel : PageModel
{
    public string ClinicName => "Janaki Dental Clinic";

    public void OnGet()
    {
    }
}
