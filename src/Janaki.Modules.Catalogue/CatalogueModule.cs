using Janaki.Contracts;
using Janaki.Modules.Catalogue.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Janaki.Modules.Catalogue;

internal sealed record CatalogueSchemaInfo(string ModuleName, string SchemaName);

internal interface ICatalogueStatusRepository
{
    Task<CatalogueSchemaInfo> ReadSchemaInfoAsync(CancellationToken cancellationToken);
}

internal interface ICatalogueStatusService : IModuleDescriptor;

internal sealed class CatalogueStatusService(ICatalogueStatusRepository repository) : ICatalogueStatusService
{
    public string ModuleName => "Catalogue";

    public string SchemaName => "catalogue";

    public async Task<ModuleStatusDto> GetStatusAsync(CancellationToken cancellationToken)
    {
        var info = await repository.ReadSchemaInfoAsync(cancellationToken);
        return new ModuleStatusDto(info.ModuleName, info.SchemaName, IsRegistered: true);
    }
}

internal sealed class CatalogueStatusRepository : ICatalogueStatusRepository
{
    public Task<CatalogueSchemaInfo> ReadSchemaInfoAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new CatalogueSchemaInfo("Catalogue", "catalogue"));
    }
}

public static class CatalogueModuleExtensions
{
    public static IServiceCollection AddCatalogueModule(this IServiceCollection services)
    {
        services.AddScoped<ICatalogueStatusRepository, CatalogueStatusRepository>();
        services.AddScoped<ICatalogueStatusService, CatalogueStatusService>();
        services.AddScoped<IModuleDescriptor>(sp => sp.GetRequiredService<ICatalogueStatusService>());
        services.AddSingleton<ITreatmentValidator, TreatmentValidator>();
        services.AddScoped<CatalogueApplicationService>();
        services.AddScoped<ITreatmentCatalogueApplicationPort>(sp => sp.GetRequiredService<CatalogueApplicationService>());
        services.AddScoped<ITreatmentCataloguePort>(sp => sp.GetRequiredService<CatalogueApplicationService>());
        return services;
    }
}
