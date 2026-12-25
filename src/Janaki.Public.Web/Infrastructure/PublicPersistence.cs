using Janaki.Public.Web.Application;
using Janaki.Public.Web.Domain;
using Npgsql;

namespace Janaki.Public.Web.Infrastructure;

internal static class PublicPersistence
{
    internal static void Register(WebApplicationBuilder builder) =>
        builder.Services.AddSingleton<IPublicRequestRepository>(CreateRepository);

    private static IPublicRequestRepository CreateRepository(IServiceProvider services)
    {
        var config = services.GetRequiredService<IConfiguration>()["PublicSynthetic:ConnectionString"];
        var environment = services.GetRequiredService<IHostEnvironment>();
        return TryGetSyntheticConnection(environment, config, out var connection)
            ? new PostgresPublicRequestRepository(NpgsqlDataSource.Create(connection))
            : new UnavailablePublicRequestRepository();
    }

    private static bool TryGetSyntheticConnection(IHostEnvironment environment, string? config, out string connection)
    {
        connection = string.Empty;
        if (!(environment.IsDevelopment() || environment.IsEnvironment("Testing")) || string.IsNullOrWhiteSpace(config))
            return false;
        var parsed = new NpgsqlConnectionStringBuilder(config);
        if (!IsLocalPublicRole(parsed))
            return false;
        connection = parsed.ConnectionString;
        return true;
    }

    private static bool IsLocalPublicRole(NpgsqlConnectionStringBuilder config) =>
        config.Host is "localhost" or "127.0.0.1" or "::1"
        && config.Database == "janaki_public_dev" && config.Username == "janaki_public_app";
}

internal sealed class UnavailablePublicRequestRepository : IPublicRequestRepository
{
    public bool IsAvailable => false;

    public Task<RequestOutcome> StoreAsync(SyntheticRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(RequestOutcome.Unavailable);
}
