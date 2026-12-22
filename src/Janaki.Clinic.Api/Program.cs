using Janaki.Clinic.Api.Application;
using Janaki.Infrastructure;
using Janaki.Modules.Access;
using Janaki.Modules.Appointments;
using Janaki.Modules.Billing;
using Janaki.Modules.Catalogue;
using Janaki.Modules.Clinical;
using Janaki.Modules.Patients;

namespace Janaki.Clinic.Api;

public sealed class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        ConfigureServices(builder.Services);
        var app = builder.Build();
        ConfigurePipeline(app);
        app.Run();
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        services.AddProblemDetails();
        services.AddControllers();
        services.AddJanakiInfrastructure();
        services.AddScoped<IPlatformStatusService, PlatformStatusService>();
        RegisterClinicModules(services);
    }

    private static void RegisterClinicModules(IServiceCollection services)
    {
        services.AddPatientsModule();
        services.AddAppointmentsModule();
        services.AddClinicalModule();
        services.AddBillingModule();
        services.AddCatalogueModule();
        services.AddAccessModule();
    }

    private static void ConfigurePipeline(WebApplication app)
    {
        app.UseNoStoreApiHeaders();
        app.UseExceptionHandler();
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.MapControllers();
        app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
        app.Map("/api/{**slug}", () => Results.NotFound(new { error = "not_found" }));
        app.MapFallbackToFile("index.html");
    }
}
