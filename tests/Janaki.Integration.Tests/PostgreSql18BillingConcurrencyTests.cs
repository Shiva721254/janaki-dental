using Janaki.Contracts;
using Janaki.Infrastructure;
using Janaki.Infrastructure.Persistence;
using Janaki.Modules.Access;
using Janaki.Modules.Appointments;
using Janaki.Modules.Billing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class PostgreSql18BillingConcurrencyTests : IAsyncLifetime
{
    private const int Attempts = 6;
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine")
        .WithDatabase("janaki_clinic")
        .WithUsername("janaki_migrator")
        .WithPassword("synthetic-test-only")
        .Build();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        var migrator = new ClinicDatabaseMigrator(_container.GetConnectionString());
        await migrator.ApplySqlAsync(ClinicDatabaseFoundationSql.ProvisionSixSchemasSql, None);
        await migrator.ApplySqlAsync(AppointmentsSchemaMigration.InitialSchemaSql, None);
        await migrator.ApplySqlAsync(ClinicDatabaseFoundationSql.ProvisionSeparatedRolesSql, None);
        await migrator.ApplySqlAsync(AccessSchemaMigration.UpSql, None);
        await migrator.ApplySqlAsync(AccessSchemaMigration.GrantRuntimeRoleSql, None);
        await migrator.ApplySqlAsync(ClinicalBillingSchemaMigration.Sql, None);
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    [Fact]
    public async Task ConcurrentCashPaymentsNeverPayAnInvoiceTwice()
    {
        using var provider = BuildProvider();
        var (reception, _) = await SeedStaffAsync(provider);
        var invoice = await SeedInvoiceAsync(provider, reception);
        var results = await RunTogetherAsync(provider, port => port.RecordPaymentAsync(reception, Cash(invoice, Guid.NewGuid()), None));
        Assert.Single(results, r => r.Data!.Status == PaymentStatus.Accepted);
        Assert.Equal(Attempts - 1, results.Count(r => r.Data!.IsOverpaymentHold));
        var saved = await UseAsync(provider, port => port.GetInvoiceAsync(reception, invoice, None));
        Assert.Equal((1000m, 0m, 0m), (saved!.AcceptedPaidNpr, saved.ConfirmedDueNpr, saved.CreditNpr));
    }

    [Fact]
    public async Task ConcurrentRetriesOfOnePaymentSaveItOnce()
    {
        using var provider = BuildProvider();
        var (reception, _) = await SeedStaffAsync(provider);
        var invoice = await SeedInvoiceAsync(provider, reception);
        var request = Cash(invoice, Guid.NewGuid());
        var results = await RunTogetherAsync(provider, port => port.RecordPaymentAsync(reception, request, None));
        Assert.Single(results, r => r.Outcome == "accepted");
        Assert.Equal(Attempts - 1, results.Count(r => r.Outcome == "idempotent_replay"));
    }

    [Fact]
    public async Task ConcurrentApprovalsApplyOneDiscountOnce()
    {
        using var provider = BuildProvider();
        var (reception, owner) = await SeedStaffAsync(provider);
        var invoice = await SeedInvoiceAsync(provider, reception);
        var id = await RequestAsync(provider, reception, new(Guid.NewGuid(), invoice, null, BillingAdjustmentType.Discount, 200m, "Courtesy"));
        var results = await RunTogetherAsync(provider, port => port.DecideAdjustmentAsync(owner, id, new(true, "Checked"), None));
        Assert.Single(results, r => r.Outcome == "accepted");
        var saved = await UseAsync(provider, port => port.GetInvoiceAsync(reception, invoice, None));
        Assert.Equal((200m, 800m), (saved!.DiscountTotalNpr, saved.NetTotalNpr));
    }

    [Fact]
    public async Task PartialReversalsReturnOnlyTheirAmountUntilThePaymentIsUsedUp()
    {
        using var provider = BuildProvider();
        var (reception, owner) = await SeedStaffAsync(provider);
        var invoice = await SeedInvoiceAsync(provider, reception);
        var request = Cash(invoice, Guid.NewGuid());
        await UseAsync(provider, port => port.RecordPaymentAsync(reception, request, None));
        await ReverseAsync(provider, reception, owner, request, 300m);
        await AssertPaymentAsync(provider, reception, invoice, (PaymentStatus.Accepted, 300m, 300m));
        await ReverseAsync(provider, reception, owner, request, 700m);
        await AssertPaymentAsync(provider, reception, invoice, (PaymentStatus.Reversed, 1000m, 1000m));
    }

    [Fact]
    public async Task ConcurrentIssueUsesOneSerialNumber()
    {
        using var provider = BuildProvider();
        var (reception, _) = await SeedStaffAsync(provider);
        var draft = await SeedInvoiceAsync(provider, reception, InvoiceStatus.Draft);
        var results = await RunTogetherAsync(provider, port => port.IssueInvoiceAsync(reception, draft, new(1), None));
        Assert.EndsWith("-0001", Assert.Single(results, r => r.Outcome == "accepted").Data!.SerialNumber, StringComparison.Ordinal);
        var next = await SeedInvoiceAsync(provider, reception, InvoiceStatus.Draft);
        var issued = await UseAsync(provider, port => port.IssueInvoiceAsync(reception, next, new(1), None));
        Assert.EndsWith("-0002", issued.Data!.SerialNumber, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReportCountsMoneyOnItsOwnDay()
    {
        using var provider = BuildProvider();
        var (reception, _) = await SeedStaffAsync(provider);
        var invoice = await SeedInvoiceAsync(provider, reception);
        await UseAsync(provider, port => port.RecordPaymentAsync(reception, Cash(invoice, Guid.NewGuid()), None));
        var issuedDay = await UseAsync(provider, port => port.GetDailySummaryAsync(reception, new DateOnly(2027, 1, 1), None));
        Assert.Equal((1, 1000m, 0m), (issuedDay.IssuedInvoiceCount, issuedDay.TotalInvoicedNpr, issuedDay.AcceptedCashNpr));
        var paidDay = await UseAsync(provider, port => port.GetDailySummaryAsync(reception, new DateOnly(2027, 1, 3), None));
        Assert.Equal((0, 0m, 1000m), (paidDay.IssuedInvoiceCount, paidDay.TotalInvoicedNpr, paidDay.AcceptedCashNpr));
    }

    private static async Task AssertPaymentAsync(
        ServiceProvider provider, Guid actor, Guid invoice, (string Status, decimal Reversed, decimal Due) expected)
    {
        var receipt = await UseAsync(provider, port => port.GetReceiptAsync(actor, invoice, None));
        var payment = Assert.Single(receipt!.Payments);
        Assert.Equal(expected, (payment.Status, payment.ReversedNpr, receipt.Invoice.ConfirmedDueNpr));
    }

    private static async Task ReverseAsync(ServiceProvider provider, Guid maker, Guid checker, RecordPaymentRequest payment, decimal amount)
    {
        var id = await RequestAsync(provider, maker,
            new(Guid.NewGuid(), payment.InvoiceId, payment.PaymentId, BillingAdjustmentType.Reversal, amount, "Returned"));
        var decided = await UseAsync(provider, port => port.DecideAdjustmentAsync(checker, id, new(true, "Checked"), None));
        Assert.Equal("accepted", decided.Outcome);
    }

    private static async Task<Guid> RequestAsync(ServiceProvider provider, Guid maker, RequestBillingAdjustmentRequest request)
    {
        Assert.Equal("accepted", (await UseAsync(provider, port => port.RequestAdjustmentAsync(maker, request, None))).Outcome);
        return request.AdjustmentId;
    }

    private static RecordPaymentRequest Cash(Guid invoice, Guid operation) =>
        new(Guid.NewGuid(), operation, "hash", invoice, PaymentMethod.Cash, 1000m);

    private static Task<T[]> RunTogetherAsync<T>(ServiceProvider provider, Func<IBillingManagementPort, Task<T>> action) =>
        Task.WhenAll(Enumerable.Range(0, Attempts).Select(_ => Task.Run(() => UseAsync(provider, action))));

    private static async Task<T> UseAsync<T>(ServiceProvider provider, Func<IBillingManagementPort, Task<T>> action)
    {
        await using var scope = provider.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IBillingManagementPort>());
    }

    private static async Task<(Guid Reception, Guid Owner)> SeedStaffAsync(ServiceProvider provider) =>
        (await SeedAccountAsync(provider, ClinicRole.Receptionist),
         await SeedAccountAsync(provider, ClinicRole.Owner));

    private static async Task<Guid> SeedAccountAsync(ServiceProvider provider, ClinicRole role)
    {
        await using var scope = provider.CreateAsyncScope();
        var id = Guid.NewGuid();
        var record = new StaffAccountRecord(id, $"synthetic-{id:N}", "Synthetic Staff", "not-a-login-hash",
            Guid.NewGuid().ToString(), "not-a-login-secret", -1, true, 0, null, [role]);
        await scope.ServiceProvider.GetRequiredService<IStaffAccountStore>().CreateAsync(record, [], None);
        return id;
    }

    private static async Task<Guid> SeedInvoiceAsync(ServiceProvider provider, Guid actor, string status = InvoiceStatus.Issued)
    {
        await using var scope = provider.CreateAsyncScope();
        var day = new DateTimeOffset(2027, 1, 1, 6, 0, 0, TimeSpan.Zero);
        var line = new InvoiceLineItemRecord(Guid.NewGuid(), null, "Synthetic filling", 1, 1000m, 1000m);
        var invoice = new InvoiceRecord(Guid.NewGuid(), Guid.NewGuid(), null, null, status, [line],
            1000m, 0m, 1000m, null, actor, day, status == InvoiceStatus.Issued ? day : null, 1);
        Assert.True(await scope.ServiceProvider.GetRequiredService<IBillingRepository>().TryInsertInvoiceAsync(invoice, None));
        return invoice.InvoiceId;
    }

    private ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddJanakiInfrastructure(RuntimeConnectionString());
        services.AddAccessModule();
        services.AddBillingModule();
        services.AddSingleton<IPatientSummaryPort>(new NoPatients());
        services.AddSingleton<IClinicClock>(new LaterDayClock());
        return services.BuildServiceProvider();
    }

    private string RuntimeConnectionString() => new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
    {
        Username = "janaki_clinic_app",
        Password = "synthetic-clinic-app-pw"
    }.ConnectionString;

    private sealed class LaterDayClock : IClinicClock
    {
        public DateTimeOffset UtcNow => new(2027, 1, 3, 6, 0, 0, TimeSpan.Zero);
        public string ClinicTimeZoneId => "Asia/Kathmandu";
        public DateTimeOffset ToClinicTime(DateTimeOffset utcInstant) => utcInstant.ToOffset(TimeSpan.FromMinutes(345));
    }

    private sealed class NoPatients : IPatientSummaryPort
    {
        public Task<PatientSummaryDto?> FindAsync(Guid actorAccountId, Guid patientId, CancellationToken cancellationToken) =>
            Task.FromResult<PatientSummaryDto?>(null);

        public Task<PatientSummaryDto?> FindForBookingAsync(Guid actorAccountId, Guid patientId, CancellationToken cancellationToken) =>
            Task.FromResult<PatientSummaryDto?>(null);
    }
}
