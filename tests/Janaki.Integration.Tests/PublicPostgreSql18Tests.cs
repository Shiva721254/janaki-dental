using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class PublicPostgreSql18Tests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine")
        .WithDatabase("janaki_public_dev")
        .WithUsername("janaki_migrator")
        .WithPassword("synthetic-public-migrator")
        .Build();

    private const string Provision = """
        CREATE ROLE janaki_public_app LOGIN PASSWORD 'synthetic-public-test';
        REVOKE CONNECT ON DATABASE janaki_public_dev FROM PUBLIC;
        GRANT CONNECT ON DATABASE janaki_public_dev TO janaki_public_app;
        REVOKE CREATE ON SCHEMA public FROM PUBLIC;
        """;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        await RunMigrationAsync(Provision);
        await RunMigrationAsync(await ReadMigrationAsync());
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();

    [Fact]
    public async Task PublicRequestIsPersistedAndRepeatDoesNotCreateSecondRecord()
    {
        await using var factory = CreateFactory();
        using var client = PublicWebsitePreviewTests.CreateHttpsClient(factory);
        var fields = await PublicWebsitePreviewTests.GetFieldsAsync(client);
        await PublicWebsitePreviewTests.AssertPostAsync(client, fields, "Example request received");
        await PublicWebsitePreviewTests.AssertPostAsync(client, fields, "Example request received");
        fields["OnBehalf"] = "self";
        await PublicWebsitePreviewTests.AssertPostAsync(client, fields, "already has different answers");
        Assert.Equal(1L, await CountRequestsAsync());
    }

    [Fact]
    public async Task PublicRuntimeRoleCannotUpdateRequests()
    {
        await using var connection = new NpgsqlConnection(PublicConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("UPDATE public_web.synthetic_request SET contact='0000000001';", connection);
        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
        Assert.Equal("42501", error.SqlState);
    }

    private async Task RunMigrationAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_container.GetConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<string> ReadMigrationAsync()
    {
        var assembly = typeof(Janaki.Public.Web.Program).Assembly;
        var name = assembly.GetManifestResourceNames().Single(n => n.EndsWith("001_public_request.sql", StringComparison.Ordinal));
        await using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync();
    }

    private string PublicConnectionString()
    {
        var builder = new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Username = "janaki_public_app",
            Password = "synthetic-public-test"
        };
        return builder.ConnectionString;
    }

    private WebApplicationFactory<Janaki.Public.Web.Program> CreateFactory() =>
        new WebApplicationFactory<Janaki.Public.Web.Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["PublicSynthetic:ConnectionString"] = PublicConnectionString() }));
        });

    private async Task<long> CountRequestsAsync()
    {
        await using var connection = new NpgsqlConnection(_container.GetConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT count(*) FROM public_web.synthetic_request;", connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }
}
