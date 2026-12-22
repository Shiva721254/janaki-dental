namespace Janaki.Contracts;

public interface IClinicClock
{
    DateTimeOffset UtcNow { get; }

    string ClinicTimeZoneId { get; }

    DateTimeOffset ToClinicTime(DateTimeOffset utcInstant);
}

public sealed record ModuleStatusDto(
    string ModuleName,
    string SchemaName,
    bool IsRegistered);

public interface IModuleDescriptor
{
    string ModuleName { get; }

    string SchemaName { get; }

    Task<ModuleStatusDto> GetStatusAsync(CancellationToken cancellationToken);
}
