using Janaki.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Janaki.Modules.Billing;

internal sealed record BillingSchemaInfo(string ModuleName, string SchemaName);

internal interface IBillingStatusRepository
{
    Task<BillingSchemaInfo> ReadSchemaInfoAsync(CancellationToken cancellationToken);
}

internal interface IBillingStatusService : IModuleDescriptor;

internal sealed class BillingStatusService(IBillingStatusRepository repository) : IBillingStatusService
{
    public string ModuleName => "Billing";

    public string SchemaName => "billing";

    public async Task<ModuleStatusDto> GetStatusAsync(CancellationToken cancellationToken)
    {
        var info = await repository.ReadSchemaInfoAsync(cancellationToken);
        return new ModuleStatusDto(info.ModuleName, info.SchemaName, IsRegistered: true);
    }
}

internal sealed class BillingStatusRepository : IBillingStatusRepository
{
    public Task<BillingSchemaInfo> ReadSchemaInfoAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new BillingSchemaInfo("Billing", "billing"));
    }
}

public static class BillingModuleExtensions
{
    public static IServiceCollection AddBillingModule(this IServiceCollection services)
    {
        services.AddScoped<IBillingStatusRepository, BillingStatusRepository>();
        services.AddScoped<IBillingStatusService, BillingStatusService>();
        services.AddScoped<IModuleDescriptor>(sp => sp.GetRequiredService<IBillingStatusService>());
        services.AddScoped<BillingAuthorizationGuard>();
        services.AddScoped<BillingAdjustmentProcessor>();
        services.AddScoped<BillingExportService>();
        services.AddScoped<IBillingManagementPort, BillingManagementService>();
        return services;
    }
}
