using Janaki.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Janaki.Modules.Clinical;

internal sealed record ClinicalSchemaInfo(string ModuleName, string SchemaName);

internal interface IClinicalStatusRepository
{
    Task<ClinicalSchemaInfo> ReadSchemaInfoAsync(CancellationToken cancellationToken);
}

internal interface IClinicalStatusService : IModuleDescriptor;

internal sealed class ClinicalStatusService(IClinicalStatusRepository repository) : IClinicalStatusService
{
    public string ModuleName => "Clinical";

    public string SchemaName => "clinical";

    public async Task<ModuleStatusDto> GetStatusAsync(CancellationToken cancellationToken)
    {
        var info = await repository.ReadSchemaInfoAsync(cancellationToken);
        return new ModuleStatusDto(info.ModuleName, info.SchemaName, IsRegistered: true);
    }
}

internal sealed class ClinicalStatusRepository : IClinicalStatusRepository
{
    public Task<ClinicalSchemaInfo> ReadSchemaInfoAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new ClinicalSchemaInfo("Clinical", "clinical"));
    }
}

public static class ClinicalModuleExtensions
{
    public static IServiceCollection AddClinicalModule(this IServiceCollection services)
    {
        services.AddScoped<ClinicalManagementService>();
        services.AddScoped<IClinicalManagementPort>(sp => sp.GetRequiredService<ClinicalManagementService>());
        services.AddScoped<IClinicalStatusRepository, ClinicalStatusRepository>();
        services.AddScoped<IClinicalStatusService, ClinicalStatusService>();
        services.AddScoped<IModuleDescriptor>(sp => sp.GetRequiredService<IClinicalStatusService>());
        return services;
    }
}
