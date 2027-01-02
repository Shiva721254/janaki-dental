using Janaki.Public.Web.Configuration;
using Microsoft.Extensions.Options;

namespace Janaki.Public.Web.Infrastructure;

/// <summary>Response rules that differ between the labelled preview and the published website.</summary>
internal static class PublishedSite
{
    private static readonly string[] PreviewOnlyPages = ["/Team", "/Request"];

    internal static Task ApplyAsync(HttpContext context, Func<Task> next)
    {
        var site = context.RequestServices.GetRequiredService<IOptions<ClinicSiteOptions>>().Value;
        ApplyIndexingAndCaching(context, site);
        if (!site.IsPublished) return next();
        if (context.Request.Path.Equals("/robots.txt", StringComparison.OrdinalIgnoreCase))
            return Results.Text(site.BuildRobotsText()).ExecuteAsync(context);
        return IsPreviewOnly(context.Request.Path) ? Results.NotFound().ExecuteAsync(context) : next();
    }

    private static void ApplyIndexingAndCaching(HttpContext context, ClinicSiteOptions site)
    {
        if (!site.IsIndexable) context.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        context.Response.Headers.CacheControl = !site.IsPublished ? "no-store"
            : IsStaticAsset(context.Request.Path) ? "public, max-age=3600" : "no-cache";
    }

    private static bool IsStaticAsset(PathString path) =>
        path.StartsWithSegments("/images") || path.StartsWithSegments("/css");

    private static bool IsPreviewOnly(PathString path) =>
        PreviewOnlyPages.Any(page => path.StartsWithSegments(page, StringComparison.OrdinalIgnoreCase));
}
