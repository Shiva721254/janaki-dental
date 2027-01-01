using Janaki.Contracts;

namespace Janaki.Modules.Appointments;

internal sealed class PublicRequestInboxService(
    IPublicRequestInboxRepository repository,
    IStaffAccountStore staffAccounts,
    IAuthorizationPort authorization,
    IActivityAuditPort audit,
    IClinicClock clock) : IPublicRequestInboxPort
{
    public async Task<PublicRequestPullResult> PullAndAcknowledgeAsync(
        Guid actorAccountId, PulledPublicRequestInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        await RequirePermissionAsync(
            actorAccountId, ClinicPermissions.AppointmentsWrite,
            "appointments.public_request.pull", input.ExternalRequestId.ToString(), cancellationToken);
        ValidatePullInput(input);
        var existing = await repository.FindAsync(input.ExternalRequestId, cancellationToken);
        if (existing is not null) return await HandleExistingAsync(actorAccountId, existing, BuildPendingRecord(input), cancellationToken);
        return await InsertNewRequestAsync(actorAccountId, input, cancellationToken);
    }

    public async Task<IReadOnlyList<PulledPublicRequestDto>> ListPendingAsync(
        Guid actorAccountId, CancellationToken cancellationToken)
    {
        var correlation = Guid.NewGuid().ToString();
        await RequirePermissionAsync(
            actorAccountId, ClinicPermissions.AppointmentsRead,
            "appointments.public_request.list", correlation, cancellationToken);
        var rows = await repository.ListPendingAsync(cancellationToken);
        await AuditAsync(actorAccountId, "appointments.public_request.list", correlation, "allowed", cancellationToken);
        return rows.OrderBy(r => r.PreferredDate).ThenBy(r => r.SubmittedUtc).Select(ToDto).ToArray();
    }

    public async Task<PublicRequestPullResult> MarkReviewedAsync(
        Guid actorAccountId, Guid externalRequestId, bool convertedToDraft, string? note, CancellationToken cancellationToken)
    {
        await RequirePermissionAsync(
            actorAccountId, ClinicPermissions.AppointmentsWrite,
            "appointments.public_request.review", externalRequestId.ToString(), cancellationToken);
        var existing = await repository.FindAsync(externalRequestId, cancellationToken);
        if (existing is null) return await FinishAsync(actorAccountId, "appointments.public_request.review", externalRequestId, new("not_found"), cancellationToken);
        if (!string.Equals(existing.Status, PulledRequestStatus.PendingReview, StringComparison.Ordinal))
            return await FinishAsync(actorAccountId, "appointments.public_request.review", externalRequestId, new("invalid_state", ToDto(existing)), cancellationToken);
        return await ApplyReviewAsync(actorAccountId, existing, convertedToDraft, note, cancellationToken);
    }

    private async Task<PublicRequestPullResult> InsertNewRequestAsync(
        Guid actorAccountId, PulledPublicRequestInput input, CancellationToken ct)
    {
        var record = BuildPendingRecord(input);
        if (await repository.TryInsertAsync(record, ct))
        {
            await AuditAsync(actorAccountId, "appointments.public_request.pulled", record.ExternalRequestId.ToString(), "accepted", ct);
            return new("accepted", ToDto(record));
        }
        var existing = await repository.FindAsync(record.ExternalRequestId, ct);
        return existing is null ? new("conflict") : await HandleExistingAsync(actorAccountId, existing, record, ct);
    }

    private async Task<PublicRequestPullResult> HandleExistingAsync(
        Guid actorAccountId, PulledPublicRequestRecord existing, PulledPublicRequestRecord received, CancellationToken ct)
    {
        if (IsSameRequest(existing, received))
        {
            await AuditAsync(actorAccountId, "appointments.public_request.pulled", existing.ExternalRequestId.ToString(), "idempotent_replay", ct);
            return new("idempotent_replay", ToDto(existing));
        }
        await AuditAsync(actorAccountId, "appointments.public_request.tampered", existing.ExternalRequestId.ToString(), "payload_hash_mismatch", ct);
        return new("payload_hash_mismatch");
    }

    // The hash comes with the request, so the visible fields are compared as well.
    private static bool IsSameRequest(PulledPublicRequestRecord existing, PulledPublicRequestRecord received) =>
        string.Equals(existing.PayloadHash, received.PayloadHash, StringComparison.Ordinal)
        && string.Equals(existing.RequesterLabel, received.RequesterLabel, StringComparison.Ordinal)
        && string.Equals(existing.PreferredTreatmentCode, received.PreferredTreatmentCode, StringComparison.Ordinal)
        && existing.PreferredDate == received.PreferredDate
        && string.Equals(existing.PreferredWindow, received.PreferredWindow, StringComparison.Ordinal);

    private async Task<PublicRequestPullResult> ApplyReviewAsync(
        Guid actorAccountId, PulledPublicRequestRecord existing, bool convertedToDraft, string? note, CancellationToken ct)
    {
        var newStatus = convertedToDraft ? PulledRequestStatus.ReviewedAsDraft : PulledRequestStatus.Dismissed;
        var reviewedUtc = clock.UtcNow;
        var trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        var updated = await repository.TryUpdateStatusAsync(
            existing.ExternalRequestId, PulledRequestStatus.PendingReview, newStatus, actorAccountId, reviewedUtc, trimmedNote, ct);
        if (!updated) return await FinishAsync(actorAccountId, "appointments.public_request.review", existing.ExternalRequestId, new("invalid_state"), ct);
        var updatedRecord = existing with { Status = newStatus, ReviewedByAccountId = actorAccountId, ReviewedUtc = reviewedUtc, ReviewNote = trimmedNote };
        return await FinishAsync(actorAccountId, "appointments.public_request.review", existing.ExternalRequestId, new("accepted", ToDto(updatedRecord)), ct);
    }

    private static void ValidatePullInput(PulledPublicRequestInput input)
    {
        if (input.ExternalRequestId == Guid.Empty) throw new ArgumentException("invalid_external_request_id", nameof(input));
        if (string.IsNullOrWhiteSpace(input.PayloadHash)) throw new ArgumentException("invalid_payload_hash", nameof(input));
        if (string.IsNullOrWhiteSpace(input.RequesterLabel)) throw new ArgumentException("invalid_requester_label", nameof(input));
        if (string.IsNullOrWhiteSpace(input.PreferredTreatmentCode)) throw new ArgumentException("invalid_treatment_code", nameof(input));
        if (string.IsNullOrWhiteSpace(input.PreferredWindow)) throw new ArgumentException("invalid_preferred_window", nameof(input));
    }

    private PulledPublicRequestRecord BuildPendingRecord(PulledPublicRequestInput input) => new(
        input.ExternalRequestId, input.PayloadHash.Trim(), input.RequesterLabel.Trim(),
        input.PreferredTreatmentCode.Trim(), input.PreferredDate, input.PreferredWindow.Trim(),
        PulledRequestStatus.PendingReview, input.SubmittedUtc, clock.UtcNow, null, null, null);

    private static PulledPublicRequestDto ToDto(PulledPublicRequestRecord r) => new(
        r.ExternalRequestId, r.RequesterLabel, r.PreferredTreatmentCode,
        r.PreferredDate, r.PreferredWindow, r.Status,
        r.SubmittedUtc, r.PulledUtc, r.ReviewedByAccountId, r.ReviewedUtc, r.ReviewNote);

    private async Task RequirePermissionAsync(
        Guid actorAccountId, string permission, string action, string resourceId, CancellationToken ct)
    {
        var actor = await staffAccounts.FindByIdAsync(actorAccountId, ct);
        var allowed = actor is not null && actor.IsActive && authorization.HasPermission(actor.Roles, permission);
        if (allowed) return;
        await AuditAsync(actorAccountId, action, resourceId, "denied", ct);
        throw new UnauthorizedAccessException("appointments_public_request_access_denied");
    }

    private async Task<PublicRequestPullResult> FinishAsync(
        Guid actorAccountId, string action, Guid requestId, PublicRequestPullResult result, CancellationToken ct)
    {
        await AuditAsync(actorAccountId, action, requestId.ToString(), result.Outcome, ct);
        return result;
    }

    private Task AuditAsync(Guid actorAccountId, string action, string resourceId, string outcome, CancellationToken ct) =>
        audit.RecordAsync(actorAccountId, action, "public_request", resourceId, outcome, ct);
}
