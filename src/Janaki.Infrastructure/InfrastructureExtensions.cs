using Janaki.Contracts;
using Janaki.Infrastructure.Http;
using Janaki.Infrastructure.Persistence;
using Janaki.Infrastructure.Time;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Janaki.Infrastructure;

public static class InfrastructureExtensions
{
    public static IServiceCollection AddJanakiInfrastructure(
        this IServiceCollection services,
        string? clinicConnectionString = null)
    {
        services.AddSingleton<IClinicClock, SystemClinicClock>();
        if (string.IsNullOrWhiteSpace(clinicConnectionString))
        {
            RegisterInMemoryAccessStores(services);
            return services;
        }
        RegisterPostgresAccessStores(services, clinicConnectionString);
        return services;
    }

    public static IApplicationBuilder UseNoStoreApiHeaders(this IApplicationBuilder app) =>
        app.UseMiddleware<NoStoreApiHeadersMiddleware>();

    private static void RegisterPostgresAccessStores(IServiceCollection services, string connectionString)
    {
        services.AddSingleton(NpgsqlDataSource.Create(connectionString));
        services.AddScoped<IStaffAccountStore, PostgresStaffAccountStore>();
        services.AddScoped<ISessionStore, PostgresSessionStore>();
        services.AddScoped<IDeviceStore, PostgresDeviceStore>();
        services.AddScoped<IActivityAuditStore, PostgresActivityAuditStore>();
    }

    private static void RegisterInMemoryAccessStores(IServiceCollection services)
    {
        services.AddSingleton<IStaffAccountStore, InMemoryStaffAccountStore>();
        services.AddSingleton<ISessionStore, InMemorySessionStore>();
        services.AddSingleton<IDeviceStore, InMemoryDeviceStore>();
        services.AddSingleton<IActivityAuditStore, InMemoryActivityAuditStore>();
    }
}
