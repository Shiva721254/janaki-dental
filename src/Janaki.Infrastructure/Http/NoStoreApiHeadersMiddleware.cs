using Microsoft.AspNetCore.Http;

namespace Janaki.Infrastructure.Http;

public sealed class NoStoreApiHeadersMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            ApplyHeaders(context.Response);
            context.Response.OnStarting(() =>
            {
                ApplyHeaders(context.Response);
                return Task.CompletedTask;
            });
        }
        await next(context);
    }

    private static void ApplyHeaders(HttpResponse response)
    {
        response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
        response.Headers.Pragma = "no-cache";
    }
}
