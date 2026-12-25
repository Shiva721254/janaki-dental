namespace Janaki.Public.Web.Domain;

public sealed record SyntheticRequest(Guid RequestId, string Treatment, DateOnly PreferredDate, string Contact, string OnBehalf);

public enum RequestOutcome
{
    Received,
    Replayed,
    Invalid,
    Conflict,
    Unavailable
}
