using System.Text.Json;
using Janaki.Clinic.Api.Application;
using Janaki.Clinic.Api.Security;
using Janaki.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Janaki.Clinic.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/sync")]
public sealed class SyncController(ISyncOperationService operations, ISyncHttpRequestParser parser, ISyncReceiptSigner signer) : ControllerBase
{
    [HttpPost("operations")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(16384)]
    public async Task<IActionResult> ProcessAsync([FromBody] JsonElement body, CancellationToken ct)
    {
        try
        {
            var request = parser.Parse(body);
            var token = Request.Cookies[JanakiSessionAuthenticationHandler.SessionCookieName] ?? string.Empty;
            return MapResult(await operations.ProcessAsync(token, request, ct));
        }
        catch (ArgumentException) { return BadRequest(new { error = "invalid_sync_operation" }); }
        catch (SyncReceiptProviderUnavailableException) { return SigningUnavailable(); }
    }

    [HttpGet("receipt-keys")]
    public async Task<IActionResult> ReceiptKeysAsync(CancellationToken ct)
    {
        try { return Ok(await signer.GetVerificationKeysAsync(ct)); }
        catch (SyncReceiptProviderUnavailableException) { return SigningUnavailable(); }
    }

    private ObjectResult MapResult(SyncOperationResult result) => result.Status switch
    {
        "receipt" when result.Receipt is not null => Ok(result.Receipt),
        "denied" => StatusCode(403, new { error = "sync_access_denied" }),
        "payload_hash_mismatch" => Conflict(new { error = "payload_hash_mismatch" }),
        "identity_mismatch" => Conflict(new { error = "operation_identity_mismatch" }),
        _ => throw new InvalidOperationException("Invalid synchronization result.")
    };

    private ObjectResult SigningUnavailable() => StatusCode(503, new { error = "receipt_signing_unavailable" });
}
