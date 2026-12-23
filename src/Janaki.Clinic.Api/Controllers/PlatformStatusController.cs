using Janaki.Clinic.Api.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Janaki.Clinic.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/v1/status")]
public sealed class PlatformStatusController(IPlatformStatusService statusService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PlatformStatusResponse>> GetAsync(CancellationToken cancellationToken)
    {
        var response = await statusService.GetStatusAsync(cancellationToken);
        return Ok(response);
    }
}
