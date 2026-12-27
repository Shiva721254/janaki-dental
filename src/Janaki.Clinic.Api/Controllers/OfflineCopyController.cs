using System.Text.Json;
using Janaki.Clinic.Api.Security;
using Janaki.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Janaki.Clinic.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/offline-copy")]
public sealed class OfflineCopyController(IOfflineCopyService offlineCopy) : ControllerBase
{
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    [HttpGet]
    public async Task<IActionResult> GetAsync(CancellationToken ct)
    {
        try
        {
            var token = Request.Cookies[JanakiSessionAuthenticationHandler.SessionCookieName] ?? string.Empty;
            return new JsonResult(await offlineCopy.GetAsync(token, ct), WireOptions);
        }
        catch (UnauthorizedAccessException) { return StatusCode(403, new { error = "offline_copy_access_denied" }); }
        catch (SyncReceiptProviderUnavailableException) { return StatusCode(503, new { error = "receipt_signing_unavailable" }); }
        catch (OfflineCopyLimitException) { return StatusCode(409, new { error = "offline_copy_limit_exceeded" }); }
    }
}
