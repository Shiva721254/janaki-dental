using Janaki.Clinic.UI.Services;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

namespace Janaki.Clinic.Client;

public static class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebAssemblyHostBuilder.CreateDefault(args);
        builder.RootComponents.Add<App>("#app");
        builder.RootComponents.Add<HeadOutlet>("head::after");
        builder.Services.AddScoped(_ => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
        RegisterUiServices(builder);
        await builder.Build().RunAsync();
    }

    private static void RegisterUiServices(WebAssemblyHostBuilder builder)
    {
        var isExplicitPreview = !builder.HostEnvironment.IsProduction()
            && string.Equals(builder.Configuration["JANAKI_UI_PREVIEW_MODE"], "synthetic", StringComparison.OrdinalIgnoreCase);
        if (isExplicitPreview) builder.Services.AddClinicUiPreviewServices();
        else builder.Services.AddClinicUiBrowserServices();
    }
}
