using Janaki.Clinic.Api.Application;
using Janaki.Clinic.Api.Security;
using Janaki.Infrastructure;
using Janaki.Infrastructure.Security;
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
        builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
        ConfigureServices(builder.Services, builder.Configuration, builder.Environment);
        var app = builder.Build();
        ConfigurePipeline(app);
        app.Run();
    }

    private static void ConfigureServices(
        IServiceCollection services,
        ConfigurationManager configuration,
        IWebHostEnvironment environment)
    {
        services.AddProblemDetails();
        services.AddControllersWithViews();
        ConfigureInfrastructure(services, configuration, environment);
        services.AddAccessSecurity();
        services.AddScoped<IPlatformStatusService, PlatformStatusService>();
        services.AddSingleton<ISyncHttpRequestParser, SyncHttpRequestParser>();
        RegisterClinicModules(services);
    }

    private static void ConfigureInfrastructure(IServiceCollection services, ConfigurationManager configuration, IWebHostEnvironment environment)
    {
        services.AddJanakiInfrastructure(
            configuration.GetConnectionString("ClinicDb"),
            AllowInMemoryStores(configuration, environment),
            configuration["JANAKI_DATA_PROTECTION_KEYS_DIR"],
            EnableSyntheticDemoStores(configuration, environment));
        services.AddDevelopmentReceiptSigning(configuration, environment.EnvironmentName);
    }

    private static bool AllowInMemoryStores(ConfigurationManager configuration, IWebHostEnvironment environment) =>
        environment.IsEnvironment("Testing")
        || string.Equals(configuration["JANAKI_ALLOW_INMEMORY_STORES"], "true", StringComparison.OrdinalIgnoreCase);

    private static bool EnableSyntheticDemoStores(ConfigurationManager configuration, IWebHostEnvironment environment) =>
        !environment.IsProduction()
        && string.Equals(configuration["JANAKI_SYNTHETIC_DEMO_STORES"], "true", StringComparison.OrdinalIgnoreCase);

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
        app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = new FrameworkAssetContentTypes() });
        app.UseAuthentication();
        app.UseAuthorization();
        MapEndpoints(app);
    }

    private static void MapEndpoints(WebApplication app)
    {
        app.MapControllers();
        app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
        app.Map("/api/{**slug}", () => Results.NotFound(new { error = "not_found" })).AllowAnonymous();
        app.MapFallbackToFile("index.html").AllowAnonymous();
    }
}
