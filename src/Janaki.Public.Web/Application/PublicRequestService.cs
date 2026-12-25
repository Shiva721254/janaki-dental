using System.Globalization;
using Janaki.Public.Web.Domain;

namespace Janaki.Public.Web.Application;

public interface IPublicRequestService
{
    bool IsAvailable { get; }
    Task<RequestOutcome> SubmitAsync(Guid requestId, string? treatment, string? date, string? contact, string? onBehalf,
        CancellationToken cancellationToken);
}

public interface IPublicRequestRepository
{
    bool IsAvailable { get; }
    Task<RequestOutcome> StoreAsync(SyntheticRequest request, CancellationToken cancellationToken);
}

internal sealed class PublicRequestService(IPublicRequestRepository repository) : IPublicRequestService
{
    public bool IsAvailable => repository.IsAvailable;

    public Task<RequestOutcome> SubmitAsync(Guid requestId, string? treatment, string? date, string? contact,
        string? onBehalf, CancellationToken cancellationToken)
    {
        if (!IsValid(requestId, treatment, contact, onBehalf) || !TryReadDate(date, out var preferredDate))
            return Task.FromResult(RequestOutcome.Invalid);
        if (!repository.IsAvailable)
            return Task.FromResult(RequestOutcome.Unavailable);
        var request = new SyntheticRequest(requestId, treatment!, preferredDate, contact!, onBehalf!);
        return repository.StoreAsync(request, cancellationToken);
    }

    private static bool IsValid(Guid id, string? treatment, string? contact, string? onBehalf) =>
        id != Guid.Empty && treatment is "exam-demo" or "cleaning-demo"
        && contact is "0000000000" or "0000000001" && onBehalf is "self" or "other";

    private static bool TryReadDate(string? value, out DateOnly date) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
        && date.Year is >= 2026 and <= 2099;
}
