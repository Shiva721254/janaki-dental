using Janaki.Contracts;
using Janaki.Infrastructure.Http;
using Janaki.Infrastructure.Persistence;
using Janaki.Infrastructure.Security;
using Janaki.Infrastructure.Time;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace Janaki.Infrastructure;

public static class InfrastructureExtensions
{
    public const string DataProtectionApplicationName = "Janaki.Clinic.Platform";

    public static IServiceCollection AddJanakiInfrastructure(
        this IServiceCollection services,
        string? clinicConnectionString = null,
        bool allowInMemoryFallback = false,
        string? dataProtectionKeysDirectory = null,
        bool enableSyntheticDemoStores = false)
    {
        ConfigureDataProtection(services, dataProtectionKeysDirectory);
        services.AddSingleton<ISecretProtector, DataProtectionSecretProtector>();
        services.AddSingleton<IClinicClock, SystemClinicClock>();
        services.AddSingleton<ICanonicalSyncFingerprint, CanonicalSyncFingerprint>();
        services.TryAddScoped<ISyncReceiptKeyProvider, UnavailableSyncReceiptKeyProvider>();
        services.AddScoped<ISyncReceiptSigner, SyncReceiptSigner>();
        RegisterClinicalAndBillingStores(services);
        RegisterStores(services, clinicConnectionString, allowInMemoryFallback, enableSyntheticDemoStores);
        return services;
    }

    private static void RegisterClinicalAndBillingStores(IServiceCollection services)
    {
        services.TryAddSingleton<IClinicalRepository, InMemoryClinicalRepository>();
        services.TryAddSingleton<IBillingRepository, InMemoryBillingRepository>();
        services.TryAddSingleton<IClinicalImageStoragePort, SyntheticClinicalImageStoragePort>();
        services.TryAddSingleton<IPublicRequestInboxRepository, InMemoryPublicRequestInboxStore>();
        services.TryAddSingleton<IRecallReminderRepository, InMemoryRecallReminderStore>();
    }

    public static IApplicationBuilder UseNoStoreApiHeaders(this IApplicationBuilder app) =>
        app.UseMiddleware<NoStoreApiHeadersMiddleware>();

    private static void ConfigureDataProtection(IServiceCollection services, string? keysDirectory)
    {
        var dp = services.AddDataProtection().SetApplicationName(DataProtectionApplicationName);
        if (!string.IsNullOrWhiteSpace(keysDirectory))
        {
            Directory.CreateDirectory(keysDirectory);
            dp.PersistKeysToFileSystem(new DirectoryInfo(keysDirectory));
        }
    }

    private static void RegisterStores(
        IServiceCollection services,
        string? clinicConnectionString,
        bool allowInMemoryFallback,
        bool enableSyntheticDemoStores)
    {
        if (!string.IsNullOrWhiteSpace(clinicConnectionString))
        {
            RegisterPostgresAccessStores(services, clinicConnectionString);
            return;
        }
        if (!allowInMemoryFallback)
        {
            throw new InvalidOperationException("ConnectionStrings:ClinicDb is required when in-memory fallback is disabled.");
        }
        RegisterInMemoryAccessStores(services, enableSyntheticDemoStores);
    }

    private static void RegisterPostgresAccessStores(IServiceCollection services, string connectionString)
    {
        services.AddSingleton(NpgsqlDataSource.Create(connectionString));
        services.AddScoped<PostgresClinicTransactionScope>();
        services.AddScoped<IClinicTransactionScope>(sp => sp.GetRequiredService<PostgresClinicTransactionScope>());
        services.AddScoped<IStaffAccountStore, PostgresStaffAccountStore>();
        services.AddScoped<ISessionStore, PostgresSessionStore>();
        services.AddScoped<IDeviceStore, PostgresDeviceStore>();
        services.AddScoped<IActivityAuditStore, PostgresActivityAuditStore>();
        services.AddScoped<ISyncOperationLogStore, PostgresSyncOperationLogStore>();
        RegisterPostgresBusinessStores(services);
    }

    private static void RegisterPostgresBusinessStores(IServiceCollection services)
    {
        services.AddScoped<ITreatmentCatalogueStore, PostgresTreatmentCatalogueStore>();
        services.AddScoped<IPatientRepository, PostgresPatientRepository>();
        services.AddScoped<IPatientAssignmentRepository, PostgresPatientAssignmentRepository>();
        services.AddScoped<IAppointmentRepository, PostgresAppointmentRepository>();
        services.AddScoped<IClinicalRepository, PostgresClinicalRepository>();
        services.AddScoped<IBillingRepository, PostgresBillingRepository>();
        services.AddScoped<IPublicRequestInboxRepository, PostgresPublicRequestInboxRepository>();
        services.AddScoped<IRecallReminderRepository, PostgresRecallReminderRepository>();
    }

    private static void RegisterInMemoryAccessStores(IServiceCollection services, bool enableSyntheticDemoStores)
    {
        services.AddSingleton<IStaffAccountStore, InMemoryStaffAccountStore>();
        services.AddSingleton<ISessionStore, InMemorySessionStore>();
        services.AddSingleton<IDeviceStore, InMemoryDeviceStore>();
        services.AddSingleton<IActivityAuditStore, InMemoryActivityAuditStore>();
        if (enableSyntheticDemoStores)
            RegisterSyntheticDemoBusinessStores(services);
        else
            RegisterUnavailableBusinessStores(services);
    }

    private static void RegisterSyntheticDemoBusinessStores(IServiceCollection services)
    {
        services.AddScoped<IClinicTransactionScope, InMemoryDemoTransactionScope>();
        services.AddSingleton<InMemoryDemoAppointmentRepository>();
        services.AddSingleton<IAppointmentRepository>(sp => sp.GetRequiredService<InMemoryDemoAppointmentRepository>());
        services.AddSingleton<InMemoryDemoPatientRepository>();
        services.AddSingleton<IPatientRepository>(sp => sp.GetRequiredService<InMemoryDemoPatientRepository>());
        services.AddSingleton<IPatientAssignmentRepository>(sp => sp.GetRequiredService<InMemoryDemoPatientRepository>());
        services.AddSingleton<ITreatmentCatalogueStore, InMemoryDemoTreatmentCatalogueStore>();
        services.AddScoped<ISyncOperationLogStore, UnavailableSyncOperationLogStore>();
    }

    private static void RegisterUnavailableBusinessStores(IServiceCollection services)
    {
        services.AddScoped<ITreatmentCatalogueStore, UnavailableTreatmentCatalogueStore>();
        services.AddScoped<IPatientRepository, UnavailableP03Persistence>();
        services.AddScoped<IPatientAssignmentRepository, UnavailableP03Persistence>();
        services.AddScoped<IClinicTransactionScope, UnavailableP03Persistence>();
        services.AddScoped<IAppointmentRepository, UnavailableAppointmentRepository>();
        services.AddScoped<ISyncOperationLogStore, UnavailableSyncOperationLogStore>();
    }
}
