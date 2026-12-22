using Janaki.Contracts;

namespace Janaki.Clinic.Api.Application;

public sealed record PlatformStatusResponse(
    string Service,
    string ClinicTimeZone,
    DateTimeOffset ServerUtc,
    IReadOnlyList<ModuleStatusDto> Modules);

public interface IPlatformStatusService
{
    Task<PlatformStatusResponse> GetStatusAsync(CancellationToken cancellationToken);
}

public sealed class PlatformStatusService(
    IEnumerable<IModuleDescriptor> descriptors,
    IClinicClock clock) : IPlatformStatusService
{
    public async Task<PlatformStatusResponse> GetStatusAsync(CancellationToken cancellationToken)
    {
        var tasks = descriptors.Select(d => d.GetStatusAsync(cancellationToken));
        var modules = await Task.WhenAll(tasks);
        return new PlatformStatusResponse(
            "Janaki.Clinic.Api",
            clock.ClinicTimeZoneId,
            clock.UtcNow,
            modules.OrderBy(m => m.ModuleName, StringComparer.Ordinal).ToArray());
    }
}
