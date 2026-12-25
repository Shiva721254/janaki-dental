using Janaki.Public.Web.Application;
using Janaki.Public.Web.Infrastructure;
using Microsoft.AspNetCore.DataProtection;

namespace Janaki.Public.Web;

public sealed class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddRazorPages();
        builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        builder.Services.AddSingleton<IPublicRequestService, PublicRequestService>();
        PublicPersistence.Register(builder);
        var app = builder.Build();
        ConfigurePipeline(app);
        app.Run();
    }

    private static void ConfigurePipeline(WebApplication app)
    {
        app.UseExceptionHandler("/Error");
        app.Use(ApplyPreviewHeadersAsync);
        app.UseStaticFiles();
        app.UseRouting();
        app.MapRazorPages();
        app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "Janaki.Public.Web" }));
    }

    private static Task ApplyPreviewHeadersAsync(HttpContext context, Func<Task> next)
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        context.Response.Headers["Content-Security-Policy"] = "default-src 'self'; frame-ancestors 'none'; form-action 'self'; base-uri 'none'";
        return next();
    }
}
