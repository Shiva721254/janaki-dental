namespace Janaki.Contracts;

public static class PulledRequestStatus
{
    public const string PendingReview = "pending_review";
    public const string ReviewedAsDraft = "reviewed_as_draft";
    public const string Dismissed = "dismissed";
}

public sealed record PulledPublicRequestInput(
    Guid ExternalRequestId,
    string PayloadHash,
    string RequesterLabel,
    string PreferredTreatmentCode,
    DateOnly PreferredDate,
    string PreferredWindow,
    DateTimeOffset SubmittedUtc)
{
    public override string ToString() => $"PulledPublicRequestInput {{ ExternalRequestId = {ExternalRequestId}, PreferredDate = {PreferredDate} }}";
}

public sealed record PulledPublicRequestRecord(
    Guid ExternalRequestId,
    string PayloadHash,
    string RequesterLabel,
    string PreferredTreatmentCode,
    DateOnly PreferredDate,
    string PreferredWindow,
    string Status,
    DateTimeOffset SubmittedUtc,
    DateTimeOffset PulledUtc,
    Guid? ReviewedByAccountId,
    DateTimeOffset? ReviewedUtc,
    string? ReviewNote)
{
    public override string ToString() => $"PulledPublicRequestRecord {{ ExternalRequestId = {ExternalRequestId}, Status = {Status} }}";
}

public sealed record PulledPublicRequestDto(
    Guid ExternalRequestId,
    string RequesterLabel,
    string PreferredTreatmentCode,
    DateOnly PreferredDate,
    string PreferredWindow,
    string Status,
    DateTimeOffset SubmittedUtc,
    DateTimeOffset PulledUtc,
    Guid? ReviewedByAccountId,
    DateTimeOffset? ReviewedUtc,
    string? ReviewNote);

public sealed record PublicRequestPullResult(string Outcome, PulledPublicRequestDto? Request = null);

public interface IPublicRequestInboxRepository
{
    Task<PulledPublicRequestRecord?> FindAsync(Guid externalRequestId, CancellationToken cancellationToken);
    Task<IReadOnlyList<PulledPublicRequestRecord>> ListPendingAsync(CancellationToken cancellationToken);
    Task<bool> TryInsertAsync(PulledPublicRequestRecord record, CancellationToken cancellationToken);
    Task<bool> TryUpdateStatusAsync(
        Guid externalRequestId,
        string expectedStatus,
        string newStatus,
        Guid reviewedByAccountId,
        DateTimeOffset reviewedUtc,
        string? note,
        CancellationToken cancellationToken);
}

public interface IPublicRequestInboxPort
{
    Task<PublicRequestPullResult> PullAndAcknowledgeAsync(
        Guid actorAccountId,
        PulledPublicRequestInput input,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<PulledPublicRequestDto>> ListPendingAsync(
        Guid actorAccountId,
        CancellationToken cancellationToken);

    Task<PublicRequestPullResult> MarkReviewedAsync(
        Guid actorAccountId,
        Guid externalRequestId,
        bool convertedToDraft,
        string? note,
        CancellationToken cancellationToken);
}
