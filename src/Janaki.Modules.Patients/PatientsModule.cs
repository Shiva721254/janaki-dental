using Janaki.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Janaki.Modules.Patients;

internal sealed record PatientsSchemaInfo(string ModuleName, string SchemaName);

internal interface IPatientsStatusRepository
{
    Task<PatientsSchemaInfo> ReadSchemaInfoAsync(CancellationToken cancellationToken);
}

internal interface IPatientsStatusService : IModuleDescriptor;

internal sealed class PatientsStatusService(IPatientsStatusRepository repository) : IPatientsStatusService
{
    public string ModuleName => "Patients";

    public string SchemaName => "patients";

    public async Task<ModuleStatusDto> GetStatusAsync(CancellationToken cancellationToken)
    {
        var info = await repository.ReadSchemaInfoAsync(cancellationToken);
        return new ModuleStatusDto(info.ModuleName, info.SchemaName, IsRegistered: true);
    }
}

internal sealed class PatientsStatusRepository : IPatientsStatusRepository
{
    public Task<PatientsSchemaInfo> ReadSchemaInfoAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new PatientsSchemaInfo("Patients", "patients"));
    }
}

public static class PatientsModuleExtensions
{
    public static IServiceCollection AddPatientsModule(this IServiceCollection services)
    {
        services.AddScoped<PatientManagementService>();
        services.AddScoped<IPatientManagementPort>(sp => sp.GetRequiredService<PatientManagementService>());
        services.AddScoped<IPatientSummaryPort>(sp => sp.GetRequiredService<PatientManagementService>());
        services.AddScoped<IPatientOfflineReadPort>(sp => sp.GetRequiredService<PatientManagementService>());
        services.AddScoped<ISyncMutationParticipant>(sp => sp.GetRequiredService<PatientManagementService>());
        services.AddScoped<IPatientsStatusRepository, PatientsStatusRepository>();
        services.AddScoped<IPatientsStatusService, PatientsStatusService>();
        services.AddScoped<IModuleDescriptor>(sp => sp.GetRequiredService<IPatientsStatusService>());
        return services;
    }
}
