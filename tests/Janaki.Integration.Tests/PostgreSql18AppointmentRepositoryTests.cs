using Janaki.Contracts;
using Janaki.Infrastructure;
using Janaki.Infrastructure.Persistence;
using Janaki.Modules.Access;
using Janaki.Modules.Appointments;
using Janaki.Modules.Catalogue;
using Janaki.Modules.Patients;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed partial class PostgreSql18AppointmentRepositoryTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine")
        .WithDatabase("janaki_clinic")
        .WithUsername("janaki_migrator")
        .WithPassword("synthetic-test-only")
        .Build();

    private static readonly DateTimeOffset Start = new(2026, 12, 24, 4, 15, 0, TimeSpan.Zero);

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        var migrator = new ClinicDatabaseMigrator(_container.GetConnectionString());
        await migrator.ApplySqlAsync(ClinicDatabaseFoundationSql.ProvisionSixSchemasSql, CancellationToken.None);
        await migrator.ApplySqlAsync(AppointmentsSchemaMigration.InitialSchemaSql, CancellationToken.None);
        await migrator.ApplySqlAsync(ClinicDatabaseFoundationSql.ProvisionSeparatedRolesSql, CancellationToken.None);
        await migrator.ApplySqlAsync(AccessSchemaMigration.UpSql, CancellationToken.None);
        await migrator.ApplySqlAsync(AccessSchemaMigration.GrantRuntimeRoleSql, CancellationToken.None);
        await P03MigrationFixture.ApplyAsync(migrator);
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    [Fact]
    public async Task ConcurrentSameChairBookingHasOneWinner()
    {
        using var provider = BuildProvider();
        var results = await Task.WhenAll(InsertInScopeAsync(provider, Sample()), InsertInScopeAsync(provider, Sample()));
        Assert.Single(results, r => r == AppointmentWriteOutcome.Applied);
        Assert.Single(results, r => r == AppointmentWriteOutcome.ChairConflict);
        using var scope = provider.CreateScope();
        var rows = await Repository(scope).ListAsync(Start, Start.AddHours(1), null, CancellationToken.None);
        Assert.Single(rows);
    }

    [Fact]
    public async Task ChairConflictLeavesTransactionUsableAndAdjacentBookingSucceeds()
    {
        using var provider = BuildProvider();
        var original = Sample();
        Assert.Equal(AppointmentWriteOutcome.Applied, await InsertInScopeAsync(provider, original));
        using var scope = provider.CreateScope();
        var result = await Transaction(scope).ExecuteAsync(ct => AssertRecoveryAsync(Repository(scope), original, ct), CancellationToken.None);
        Assert.Equal(AppointmentWriteOutcome.Applied, result);
        Assert.Equal(2, (await Repository(scope).ListAsync(Start, Start.AddHours(2), null, CancellationToken.None)).Count);
    }

    private static async Task<AppointmentWriteOutcome> AssertRecoveryAsync(IAppointmentRepository repository, AppointmentRecord original, CancellationToken ct)
    {
        Assert.Equal(AppointmentWriteOutcome.ChairConflict, await repository.TryInsertAsync(Sample(), ct));
        Assert.NotNull(await repository.FindAsync(original.AppointmentId, ct));
        var adjacent = Sample() with { StartUtc = original.EndUtc, EndUtc = original.EndUtc.AddMinutes(30) };
        return await repository.TryInsertAsync(adjacent, ct);
    }

    [Fact]
    public async Task CancellationReleasesChairAndVersionCasPreventsStaleUpdate()
    {
        using var provider = BuildProvider();
        var original = Sample();
        Assert.Equal(AppointmentWriteOutcome.Applied, await InsertInScopeAsync(provider, original));
        var cancelled = original with { Status = AppointmentStatus.Cancelled, RowVersion = 2 };
        Assert.Equal(AppointmentWriteOutcome.Applied, await UpdateInScopeAsync(provider, cancelled, 1));
        Assert.Equal(AppointmentWriteOutcome.VersionConflict, await UpdateInScopeAsync(provider, original with { RowVersion = 2 }, 1));
        Assert.Equal(AppointmentWriteOutcome.Applied, await InsertInScopeAsync(provider, Sample()));
    }

    [Fact]
    public async Task RescheduleCollisionPreservesOriginalSlotAndVersion()
    {
        using var provider = BuildProvider();
        var original = Sample() with { ChairNumber = 2 };
        Assert.Equal(AppointmentWriteOutcome.Applied, await InsertInScopeAsync(provider, Sample()));
        Assert.Equal(AppointmentWriteOutcome.Applied, await InsertInScopeAsync(provider, original));
        Assert.Equal(AppointmentWriteOutcome.ChairConflict, await UpdateInScopeAsync(provider, original with { ChairNumber = 1, RowVersion = 2 }, 1));
        using var scope = provider.CreateScope();
        Assert.Equal(original, await Repository(scope).FindAsync(original.AppointmentId, CancellationToken.None));
    }

    [Fact]
    public async Task ConcurrentRescheduleToSameFreeChairHasOneWinner()
    {
        using var provider = BuildProvider();
        var first = Sample() with { ChairNumber = 2 };
        var second = Sample() with { ChairNumber = 3 };
        Assert.Equal(AppointmentWriteOutcome.Applied, await InsertInScopeAsync(provider, first));
        Assert.Equal(AppointmentWriteOutcome.Applied, await InsertInScopeAsync(provider, second));
        var results = await Task.WhenAll(UpdateInScopeAsync(provider, first with { ChairNumber = 1, RowVersion = 2 }, 1),
            UpdateInScopeAsync(provider, second with { ChairNumber = 1, RowVersion = 2 }, 1));
        Assert.Single(results, r => r == AppointmentWriteOutcome.Applied);
        Assert.Single(results, r => r == AppointmentWriteOutcome.ChairConflict);
    }

    [Fact]
    public async Task LaterFailureRollsBackSuccessfulAppointmentInsert()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var appointment = Sample();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Transaction(scope).ExecuteAsync(ct => InsertThenFailAsync(Repository(scope), appointment, ct), CancellationToken.None));
        Assert.Null(await Repository(scope).FindAsync(appointment.AppointmentId, CancellationToken.None));
    }

    private static async Task<bool> InsertThenFailAsync(IAppointmentRepository repository, AppointmentRecord appointment, CancellationToken ct)
    {
        Assert.Equal(AppointmentWriteOutcome.Applied, await repository.TryInsertAsync(appointment, ct));
        throw new InvalidOperationException("Synthetic later failure.");
    }

    [Fact]
    public async Task DayQueryUsesHalfOpenOverlapAndDentistFilter()
    {
        using var provider = BuildProvider();
        var original = Sample();
        var previous = Sample() with { StartUtc = Start.AddMinutes(-30), EndUtc = Start };
        Assert.Equal(AppointmentWriteOutcome.Applied, await InsertInScopeAsync(provider, previous));
        Assert.Equal(AppointmentWriteOutcome.Applied, await InsertInScopeAsync(provider, original));
        Assert.Equal(AppointmentWriteOutcome.Applied, await InsertInScopeAsync(provider, Sample() with { ChairNumber = 2 }));
        using var scope = provider.CreateScope();
        var rows = await Repository(scope).ListAsync(Start, Start.AddHours(1), original.DentistAccountId, CancellationToken.None);
        Assert.Equal(original, Assert.Single(rows));
    }

    private static async Task<AppointmentWriteOutcome> InsertInScopeAsync(ServiceProvider provider, AppointmentRecord appointment)
    {
        using var scope = provider.CreateScope();
        return await Transaction(scope).ExecuteAsync(ct => Repository(scope).TryInsertAsync(appointment, ct), CancellationToken.None);
    }

    private static async Task<AppointmentWriteOutcome> UpdateInScopeAsync(ServiceProvider provider, AppointmentRecord appointment, long expected)
    {
        using var scope = provider.CreateScope();
        return await Transaction(scope).ExecuteAsync(ct => Repository(scope).TryUpdateAsync(appointment, expected, ct), CancellationToken.None);
    }

    private static IAppointmentRepository Repository(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<IAppointmentRepository>();

    private static IClinicTransactionScope Transaction(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<IClinicTransactionScope>();

    private static AppointmentRecord Sample() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null,
        1, Start, Start.AddMinutes(30), AppointmentStatus.Scheduled, 1);

    private ServiceProvider BuildProvider(bool failAppointmentAudit = false, ISyncReceiptKeyProvider? keyProvider = null, string? failFinalAuditAction = null)
    {
        var services = new ServiceCollection();
        services.AddJanakiInfrastructure(RuntimeConnectionString());
        services.AddAccessModule();
        services.AddPatientsModule();
        services.AddCatalogueModule();
        services.AddAppointmentsModule();
        if (failAppointmentAudit) services.AddScoped<IActivityAuditPort, FailingAppointmentAudit>();
        if (keyProvider is not null) services.AddSingleton(keyProvider);
        if (failFinalAuditAction is not null) services.AddScoped<IActivityAuditPort>(sp => new FailingFinalAudit(sp.GetRequiredService<IActivityAuditStore>(), sp.GetRequiredService<IClinicClock>(), failFinalAuditAction));
        return services.BuildServiceProvider();
    }

    private string RuntimeConnectionString() => new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
    {
        Username = "janaki_clinic_app",
        Password = "synthetic-clinic-app-pw"
    }.ConnectionString;
}
