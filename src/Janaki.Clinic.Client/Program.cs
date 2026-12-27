using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

namespace Janaki.Clinic.Client;

public static class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebAssemblyHostBuilder.CreateDefault(args);
        RegisterRootComponents(builder);
        builder.Services.AddScoped(_ => new HttpClient
        {
            BaseAddress = new Uri(builder.HostEnvironment.BaseAddress)
        });
        await builder.Build().RunAsync();
    }

    private static void RegisterRootComponents(WebAssemblyHostBuilder builder)
    {
#if JDC_V14_SYNTHETIC_UI
        builder.RootComponents.Add<JdcV14Workspace>("#app");
#else
        builder.RootComponents.Add<App>("#app");
#endif
        builder.RootComponents.Add<HeadOutlet>("head::after");
    }
}
