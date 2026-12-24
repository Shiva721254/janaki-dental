using Janaki.Contracts;

namespace Janaki.Modules.Access;

internal sealed class SyncOperationService(IAccessAuthenticationPort authentication, IClinicTransactionScope transaction,
    IEnumerable<ISyncMutationParticipant> participants, ISyncOperationLogStore log, ICanonicalSyncFingerprint fingerprint,
    ISyncReceiptSigner signer, IActivityAuditPort audit, IClinicClock clock) : ISyncOperationService
{
    public async Task<SyncOperationResult> ProcessAsync(string sessionToken, SyncOperationRequest request, CancellationToken ct)
    {
        ValidateRequest(request);
        var session = await authentication.ValidateSessionAsync(sessionToken, ct);
        if (!Matches(session, request)) return await DenyAsync(session, request, ct);
        try
        {
            return await transaction.ExecuteAsync(token => ExecuteAsync(sessionToken, request, token), ct);
        }
        catch (UnauthorizedAccessException)
        {
            return await DenyAsync(session, request, ct);
        }
    }

    private async Task<SyncOperationResult> ExecuteAsync(string sessionToken, SyncOperationRequest request, CancellationToken ct)
    {
        await log.AcquireOperationLockAsync(request.OperationId, ct);
        var live = await authentication.ValidateSessionAsync(sessionToken, ct);
        if (!Matches(live, request)) return await DenyAsync(live, request, ct);
        var prepared = await PrepareAsync(request, ct);
        var binding = new SyncOperationBinding(request.OperationId, request.AuthorAccountId, request.DeviceId, fingerprint.Compute(prepared.Canonical));
        var replay = await log.ReadForReplayAsync(binding, ct);
        return replay.Status == SyncReplayStatus.Missing
            ? await ApplyAsync(binding, prepared, ct)
            : await ReplayAsync(binding, replay, ct);
    }

    private async Task<PreparedSyncMutation> PrepareAsync(SyncOperationRequest request, CancellationToken ct)
    {
        var participant = participants.SingleOrDefault(candidate => candidate.Supports(request.Mutation));
        if (participant is null) throw new ArgumentException("unsupported_sync_operation");
        return await participant.PrepareAsync(request.AuthorAccountId, request.Mutation, ct);
    }

    private async Task<SyncOperationResult> ApplyAsync(SyncOperationBinding binding, PreparedSyncMutation prepared, CancellationToken ct)
    {
        var result = await prepared.ApplyAsync(ct);
        var outcome = result.Outcome == "accepted" ? SyncReceiptOutcome.Accepted : SyncReceiptOutcome.Conflict;
        var content = new SyncReceiptContent(Guid.NewGuid(), binding.OperationId, binding.ActorAccountId,
            binding.DeviceId, outcome, result.RowVersion, clock.UtcNow);
        var receipt = await signer.SignAsync(content, ct);
        await log.AppendAsync(new(binding, content.SyncReceiptId, receipt), ct);
        await RecordAsync(binding.ActorAccountId, binding.OperationId, outcome, ct);
        return new("receipt", receipt);
    }

    private async Task<SyncOperationResult> ReplayAsync(SyncOperationBinding binding, SyncReplayResult replay, CancellationToken ct)
    {
        var status = replay.Status switch
        {
            SyncReplayStatus.ExactMatch => "receipt",
            SyncReplayStatus.PayloadHashMismatch => "payload_hash_mismatch",
            SyncReplayStatus.IdentityMismatch => "identity_mismatch",
            _ => throw new InvalidOperationException("Unexpected replay status.")
        };
        await RecordAsync(binding.ActorAccountId, binding.OperationId, status == "receipt" ? "replayed" : status, ct);
        return new(status, replay.Receipt);
    }

    private async Task<SyncOperationResult> DenyAsync(SessionValidationResult session, SyncOperationRequest request, CancellationToken ct)
    {
        await RecordAsync(session.IsValid ? session.AccountId : null, request.OperationId, "denied", ct);
        return new("denied");
    }

    private Task RecordAsync(Guid? actor, Guid operation, string outcome, CancellationToken ct) =>
        audit.RecordAsync(actor, "sync.operation", "sync_operation", operation.ToString("D"), outcome, ct);

    private static bool Matches(SessionValidationResult session, SyncOperationRequest request) =>
        session.IsValid && session.AccountId == request.AuthorAccountId && string.Equals(session.DeviceId, request.DeviceId, StringComparison.Ordinal);

    private static void ValidateRequest(SyncOperationRequest request)
    {
        if (request.OperationId == Guid.Empty || request.AuthorAccountId == Guid.Empty || string.IsNullOrWhiteSpace(request.DeviceId) || request.Mutation is null)
            throw new ArgumentException("invalid_sync_operation");
    }
}
