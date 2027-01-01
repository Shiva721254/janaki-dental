using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

namespace Janaki.Clinic.Client;

public static class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebAssemblyHostBuilder.CreateDefault(args);
        RegisterRootComponents(builder);
#if JDC_V15_SYNTHETIC_API
        RegisterSyntheticApi(builder);
#endif
        builder.Services.AddScoped(_ => new HttpClient
        {
            BaseAddress = new Uri(builder.HostEnvironment.BaseAddress)
        });
        builder.Services.AddScoped<ClinicMvpApiClient>();
        await builder.Build().RunAsync();
    }

    private static void RegisterRootComponents(WebAssemblyHostBuilder builder)
    {
#if JDC_V15_SYNTHETIC_API
        builder.RootComponents.Add<JdcV15Workspace>("#app");
#elif JDC_V14_SYNTHETIC_UI
        builder.RootComponents.Add<JdcV14Workspace>("#app");
#else
        builder.RootComponents.Add<App>("#app");
#endif
        builder.RootComponents.Add<HeadOutlet>("head::after");
    }

#if JDC_V15_SYNTHETIC_API
    private static void RegisterSyntheticApi(WebAssemblyHostBuilder builder)
    {
        if (!string.Equals(builder.HostEnvironment.BaseAddress, "http://127.0.0.1:18746/", StringComparison.Ordinal))
            throw new InvalidOperationException("Synthetic API workspace requires its disposable loopback host.");
        builder.Services.AddScoped<IJdcV15ReadClient, JdcV15ReadClient>();
    }
#endif
}
