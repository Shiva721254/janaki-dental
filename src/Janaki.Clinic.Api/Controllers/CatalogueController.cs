using System.Security.Claims;
using Janaki.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Janaki.Clinic.Api.Controllers;

[ApiController]
[Route("api/v1/catalogue/treatments")]
public sealed class CatalogueController(ITreatmentCatalogueApplicationPort cataloguePort) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = ClinicPermissions.CatalogueRead)]
    public async Task<ActionResult<IReadOnlyList<TreatmentDetailDto>>> ListAsync(
        [FromQuery] bool includeInactive = false,
        CancellationToken cancellationToken = default)
    {
        try { return Ok(await cataloguePort.ListAsync(GetActorId(), includeInactive, cancellationToken)); }
        catch (UnauthorizedAccessException) { return StatusCode(StatusCodes.Status403Forbidden, new { error = "forbidden" }); }
    }

    [HttpGet("{treatmentId:guid}")]
    [Authorize(Policy = ClinicPermissions.CatalogueRead)]
    public async Task<ActionResult<TreatmentDetailDto>> GetByIdAsync(
        Guid treatmentId,
        CancellationToken cancellationToken)
    {
        try
        {
            var treatment = await cataloguePort.GetByIdAsync(GetActorId(), treatmentId, cancellationToken);
            return treatment is null ? NotFound(new { error = "not_found" }) : Ok(treatment);
        }
        catch (UnauthorizedAccessException) { return StatusCode(StatusCodes.Status403Forbidden, new { error = "forbidden" }); }
    }

    [HttpPost]
    [Authorize(Policy = ClinicPermissions.CatalogueWrite)]
    [ValidateAntiForgeryToken]
    public Task<ActionResult<TreatmentDetailDto>> CreateAsync(
        [FromBody] CreateTreatmentRequest request,
        CancellationToken cancellationToken) =>
        ExecuteMutationAsync(() => cataloguePort.CreateAsync(GetActorId(), request, cancellationToken));

    [HttpPut("{treatmentId:guid}")]
    [Authorize(Policy = ClinicPermissions.CatalogueWrite)]
    [ValidateAntiForgeryToken]
    public Task<ActionResult<TreatmentDetailDto>> UpdateAsync(
        Guid treatmentId,
        [FromBody] UpdateTreatmentRequest request,
        CancellationToken cancellationToken) =>
        ExecuteMutationAsync(() => cataloguePort.UpdateAsync(GetActorId(), treatmentId, request, cancellationToken));

    [HttpPost("{treatmentId:guid}/deactivate")]
    [Authorize(Policy = ClinicPermissions.CatalogueWrite)]
    [ValidateAntiForgeryToken]
    public Task<ActionResult<TreatmentDetailDto>> DeactivateAsync(
        Guid treatmentId,
        [FromBody] TreatmentLifecycleRequest request,
        CancellationToken cancellationToken) =>
        ExecuteMutationAsync(() => cataloguePort.DeactivateAsync(GetActorId(), treatmentId, request.ExpectedRowVersion, cancellationToken));

    [HttpPost("{treatmentId:guid}/reactivate")]
    [Authorize(Policy = ClinicPermissions.CatalogueWrite)]
    [ValidateAntiForgeryToken]
    public Task<ActionResult<TreatmentDetailDto>> ReactivateAsync(
        Guid treatmentId,
        [FromBody] TreatmentLifecycleRequest request,
        CancellationToken cancellationToken) =>
        ExecuteMutationAsync(() => cataloguePort.ReactivateAsync(GetActorId(), treatmentId, request.ExpectedRowVersion, cancellationToken));

    private async Task<ActionResult<TreatmentDetailDto>> ExecuteMutationAsync(
        Func<Task<CatalogueOperationResult<TreatmentDetailDto>>> action)
    {
        try { return MapResult(await action()); }
        catch (UnauthorizedAccessException) { return StatusCode(StatusCodes.Status403Forbidden, new { error = "forbidden" }); }
    }

    private ActionResult<TreatmentDetailDto> MapResult(CatalogueOperationResult<TreatmentDetailDto> result) =>
        result.Status switch
        {
            CatalogueOperationStatus.Created => Created($"/api/v1/catalogue/treatments/{result.Value!.TreatmentId}", result.Value),
            CatalogueOperationStatus.Ok => Ok(result.Value),
            CatalogueOperationStatus.NotFound => NotFound(result.Error),
            CatalogueOperationStatus.Conflict => Conflict(result.Error),
            _ => BadRequest(result.Error)
        };

    private Guid GetActorId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
