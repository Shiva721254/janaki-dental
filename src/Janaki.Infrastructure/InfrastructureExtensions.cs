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
        string? dataProtectionKeysDirectory = null)
    {
        ConfigureDataProtection(services, dataProtectionKeysDirectory);
        services.AddSingleton<ISecretProtector, DataProtectionSecretProtector>();
        services.AddSingleton<IClinicClock, SystemClinicClock>();
        services.AddSingleton<ICanonicalSyncFingerprint, CanonicalSyncFingerprint>();
        services.TryAddScoped<ISyncReceiptKeyProvider, UnavailableSyncReceiptKeyProvider>();
        services.TryAddScoped<IOfflineRecoveryEscrowProvider, UnavailableOfflineRecoveryEscrowProvider>();
        services.AddScoped<ISyncReceiptSigner, SyncReceiptSigner>();
        RegisterStores(services, clinicConnectionString, allowInMemoryFallback);
        return services;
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

    private static void RegisterStores(IServiceCollection services, string? clinicConnectionString, bool allowInMemoryFallback)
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
        RegisterInMemoryAccessStores(services);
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
        RegisterPostgresRecoveryStores(services);
        services.AddScoped<ISyncOperationLogStore, PostgresSyncOperationLogStore>();
        RegisterPostgresBusinessStores(services);
    }

    private static void RegisterPostgresRecoveryStores(IServiceCollection services)
    {
        services.AddScoped<IOfflineRecoveryChallengeStore, PostgresOfflineRecoveryChallengeStore>();
        services.AddScoped<IOfflineRecoveryEnrollmentIntentStore, PostgresOfflineRecoveryEnrollmentIntentStore>();
    }

    private static void RegisterPostgresBusinessStores(IServiceCollection services)
    {
        services.AddScoped<ITreatmentCatalogueStore, PostgresTreatmentCatalogueStore>();
        services.AddScoped<IPatientRepository, PostgresPatientRepository>();
        services.AddScoped<IPatientAssignmentRepository, PostgresPatientAssignmentRepository>();
        services.AddScoped<IAppointmentRepository, PostgresAppointmentRepository>();
    }

    private static void RegisterInMemoryAccessStores(IServiceCollection services)
    {
        services.AddSingleton<IStaffAccountStore, InMemoryStaffAccountStore>();
        services.AddSingleton<ISessionStore, InMemorySessionStore>();
        services.AddSingleton<IDeviceStore, InMemoryDeviceStore>();
        services.AddSingleton<IActivityAuditStore, InMemoryActivityAuditStore>();
        RegisterUnavailableBusinessStores(services);
    }

    private static void RegisterUnavailableBusinessStores(IServiceCollection services)
    {
        services.AddScoped<ITreatmentCatalogueStore, UnavailableTreatmentCatalogueStore>();
        services.AddScoped<IPatientRepository, UnavailableP03Persistence>();
        services.AddScoped<IPatientAssignmentRepository, UnavailableP03Persistence>();
        services.AddScoped<IClinicTransactionScope, UnavailableP03Persistence>();
        services.AddScoped<IAppointmentRepository, UnavailableAppointmentRepository>();
        services.AddScoped<ISyncOperationLogStore, UnavailableSyncOperationLogStore>();
        services.AddScoped<IOfflineRecoveryChallengeStore, UnavailableOfflineRecoveryChallengeStore>();
        services.AddScoped<IOfflineRecoveryEnrollmentIntentStore, UnavailableOfflineRecoveryEnrollmentIntentStore>();
    }
}
