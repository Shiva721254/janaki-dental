namespace Janaki.Public.Web;

public sealed class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddRazorPages();
        var app = builder.Build();
        ConfigurePipeline(app);
        app.Run();
    }

    private static void ConfigurePipeline(WebApplication app)
    {
        app.UseExceptionHandler("/Error");
        app.UseStaticFiles();
        app.UseRouting();
        app.MapRazorPages();
        app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "Janaki.Public.Web" }));
    }
}
