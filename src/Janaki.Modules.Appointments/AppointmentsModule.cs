using Janaki.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Janaki.Modules.Appointments;

internal sealed record AppointmentsSchemaInfo(string ModuleName, string SchemaName);

internal interface IAppointmentsStatusRepository
{
    Task<AppointmentsSchemaInfo> ReadSchemaInfoAsync(CancellationToken cancellationToken);
}

internal interface IAppointmentsStatusService : IModuleDescriptor;

internal sealed class AppointmentsStatusService(IAppointmentsStatusRepository repository) : IAppointmentsStatusService
{
    public string ModuleName => "Appointments";

    public string SchemaName => "appointments";

    public async Task<ModuleStatusDto> GetStatusAsync(CancellationToken cancellationToken)
    {
        var info = await repository.ReadSchemaInfoAsync(cancellationToken);
        return new ModuleStatusDto(info.ModuleName, info.SchemaName, IsRegistered: true);
    }
}

internal sealed class AppointmentsStatusRepository : IAppointmentsStatusRepository
{
    public Task<AppointmentsSchemaInfo> ReadSchemaInfoAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new AppointmentsSchemaInfo("Appointments", "appointments"));
    }
}

public static class AppointmentsModuleExtensions
{
    public static IServiceCollection AddAppointmentsModule(this IServiceCollection services)
    {
        services.AddScoped<IPatientAssignmentPort, PatientAssignmentService>();
        services.AddScoped<AppointmentManagementService>();
        services.AddScoped<IAppointmentManagementPort>(sp => sp.GetRequiredService<AppointmentManagementService>());
        services.AddScoped<IAppointmentOfflineReadPort>(sp => sp.GetRequiredService<AppointmentManagementService>());
        services.AddScoped<ISyncMutationParticipant>(sp => sp.GetRequiredService<AppointmentManagementService>());
        services.AddScoped<IPublicRequestInboxPort, PublicRequestInboxService>();
        services.AddScoped<IRecallReminderPort, RecallReminderService>();
        RegisterStatusServices(services);
        return services;
    }

    private static void RegisterStatusServices(IServiceCollection services)
    {
        services.AddScoped<IAppointmentsStatusRepository, AppointmentsStatusRepository>();
        services.AddScoped<IAppointmentsStatusService, AppointmentsStatusService>();
        services.AddScoped<IModuleDescriptor>(sp => sp.GetRequiredService<IAppointmentsStatusService>());
    }
}
