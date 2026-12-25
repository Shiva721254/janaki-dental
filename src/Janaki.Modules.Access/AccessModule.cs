using Janaki.Contracts;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Janaki.Modules.Access;

internal sealed record AccessSchemaInfo(string ModuleName, string SchemaName);

internal interface IAccessStatusRepository
{
    Task<AccessSchemaInfo> ReadSchemaInfoAsync(CancellationToken cancellationToken);
}

internal interface IAccessStatusService : IModuleDescriptor;

internal sealed class AccessStatusService(IAccessStatusRepository repository) : IAccessStatusService
{
    public string ModuleName => "Access";

    public string SchemaName => "access";

    public async Task<ModuleStatusDto> GetStatusAsync(CancellationToken cancellationToken)
    {
        var info = await repository.ReadSchemaInfoAsync(cancellationToken);
        return new ModuleStatusDto(info.ModuleName, info.SchemaName, IsRegistered: true);
    }
}

internal sealed class AccessStatusRepository : IAccessStatusRepository
{
    public Task<AccessSchemaInfo> ReadSchemaInfoAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new AccessSchemaInfo("Access", "access"));
    }
}

public static class AccessModuleExtensions
{
    public static IServiceCollection AddAccessModule(this IServiceCollection services)
    {
        RegisterStatusServices(services);
        RegisterSecurityServices(services);
        services.AddSingleton<IOfflineRecoveryEligibilityPolicy, OfflineRecoveryEligibilityPolicy>();
        services.AddScoped<IOfflineRecoveryEnrollmentIntentService, OfflineRecoveryEnrollmentIntentService>();
        services.AddScoped<IOfflineRecoveryStepUpVerifier, OfflineRecoveryStepUpVerifier>();
        services.AddSingleton<IOfflineRecoveryRecipientKeyParser, OfflineRecoveryRecipientKeyParser>();
        services.AddScoped<IOfflineRecoveryCandidateReservationService, OfflineRecoveryCandidateReservationService>();
        return services;
    }

    private static void RegisterStatusServices(IServiceCollection services)
    {
        services.AddScoped<IAccessStatusRepository, AccessStatusRepository>();
        services.AddScoped<IAccessStatusService, AccessStatusService>();
        services.AddScoped<IModuleDescriptor>(sp => sp.GetRequiredService<IAccessStatusService>());
    }

    private static void RegisterSecurityServices(IServiceCollection services)
    {
        services.AddSingleton<IAuthorizationPort, ProvisionalPermissionMatrix>();
        services.AddSingleton<ITotpCodeProvider, Rfc6238TotpProvider>();
        services.AddSingleton<IPasswordHasher<StaffAccountRecord>, PasswordHasher<StaffAccountRecord>>();
        services.AddScoped<IActivityAuditPort, ActivityAuditService>();
        services.AddScoped<IAccessAuthenticationPort, AccessAuthenticationService>();
        services.AddScoped<IStaffAccountManagementPort, StaffAccountManagementService>();
        services.AddScoped<IDeviceRegistryPort, DeviceRegistryService>();
        services.AddScoped<ISyncOperationService, SyncOperationService>();
        services.AddScoped<IOfflineCopyService, OfflineCopyService>();
    }
}
