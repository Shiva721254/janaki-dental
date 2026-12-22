using Janaki.Contracts;
using Janaki.Infrastructure.Http;
using Janaki.Infrastructure.Time;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Janaki.Infrastructure;

public static class InfrastructureExtensions
{
    public static IServiceCollection AddJanakiInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton<IClinicClock, SystemClinicClock>();
        return services;
    }

    public static IApplicationBuilder UseNoStoreApiHeaders(this IApplicationBuilder app) =>
        app.UseMiddleware<NoStoreApiHeadersMiddleware>();
}
