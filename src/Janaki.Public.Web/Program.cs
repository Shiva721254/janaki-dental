using Janaki.Public.Web.Application;
using Janaki.Public.Web.Configuration;
using Janaki.Public.Web.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace Janaki.Public.Web;

public sealed class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddRazorPages();
        builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        builder.Services.AddSingleton<IPublicRequestService, PublicRequestService>();
        builder.Services.Configure<ClinicSiteOptions>(builder.Configuration.GetSection(ClinicSiteOptions.SectionName));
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
        app.MapGet("/sitemap.xml", GetSitemap);
    }

    private static IResult GetSitemap(IOptions<ClinicSiteOptions> options) =>
        options.Value.AllowSearchIndexing
            ? Results.Content(options.Value.BuildSitemapXml(), "application/xml")
            : Results.NotFound();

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
