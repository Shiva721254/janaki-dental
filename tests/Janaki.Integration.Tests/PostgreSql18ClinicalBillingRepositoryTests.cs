using System.Globalization;
using Janaki.Contracts;
using Janaki.Infrastructure;
using Janaki.Infrastructure.Persistence;
using Janaki.Modules.Appointments;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class PostgreSql18ClinicalBillingRepositoryTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine")
        .WithDatabase("janaki_clinic")
        .WithUsername("janaki_migrator")
        .WithPassword("synthetic-test-only")
        .Build();

    private static readonly DateTimeOffset Now = new(2027, 1, 1, 6, 0, 0, TimeSpan.Zero);

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        var migrator = new ClinicDatabaseMigrator(_container.GetConnectionString());
        await migrator.ApplySqlAsync(ClinicDatabaseFoundationSql.ProvisionSixSchemasSql, CancellationToken.None);
        await migrator.ApplySqlAsync(AppointmentsSchemaMigration.InitialSchemaSql, CancellationToken.None);
        await migrator.ApplySqlAsync(ClinicDatabaseFoundationSql.ProvisionSeparatedRolesSql, CancellationToken.None);
        await migrator.ApplySqlAsync(ClinicalBillingSchemaMigration.Sql, CancellationToken.None);
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    [Fact]
    public async Task SchemaMigrationIsRepeatableAndProvisionsAllClinicalAndBillingTables()
    {
        var migrator = new ClinicDatabaseMigrator(_container.GetConnectionString());
        await migrator.ApplySqlAsync(ClinicalBillingSchemaMigration.Sql, CancellationToken.None);
        Assert.Equal(5L, await ReadCountAsync("SELECT count(*) FROM information_schema.tables WHERE table_schema = 'clinical';"));
        Assert.Equal(4L, await ReadCountAsync("SELECT count(*) FROM information_schema.tables WHERE table_schema = 'billing';"));
    }

    [Fact]
    public async Task ClinicalRepositoryPersistsHistoryChartVisitPlanAndImageWithCasProtection()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IClinicalRepository>();
        var patientId = Guid.NewGuid();
        var visit = SampleVisit(patientId);
        Assert.True(await repo.TryInsertMedicalHistoryAsync(SampleHistory(patientId), CancellationToken.None));
        Assert.True(await repo.TryInsertDentalChartEntryAsync(SampleChart(patientId), CancellationToken.None));
        Assert.True(await repo.TryInsertVisitAsync(visit, CancellationToken.None));
        Assert.True(await repo.TryUpdateVisitAsync(visit with { Status = ClinicalVisitStatus.Finalized, FinalizedUtc = Now, RowVersion = 2 }, 1, CancellationToken.None));
        Assert.False(await repo.TryUpdateVisitAsync(visit with { RowVersion = 2 }, 1, CancellationToken.None));
    }

    [Fact]
    public async Task ClinicalRepositoryPersistsJsonbTreatmentPlanStepsAndImageLinkCorrection()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IClinicalRepository>();
        var patientId = Guid.NewGuid();
        var plan = SamplePlan(patientId);
        var image = SampleImage(patientId);
        Assert.True(await repo.TryInsertTreatmentPlanAsync(plan, CancellationToken.None));
        Assert.Single((await repo.FindTreatmentPlanAsync(plan.PlanId, CancellationToken.None))!.Steps);
        Assert.True(await repo.TryInsertImageAsync(image, CancellationToken.None));
        Assert.True(await repo.TryUpdateImageLinkAsync(image.ImageId, Guid.NewGuid(), "Synthetic link correction", CancellationToken.None));
    }

    [Fact]
    public async Task BillingRepositoryPersistsInvoicePaymentAdjustmentAndRejectsDuplicateOperationId()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IBillingRepository>();
        var invoice = SampleInvoice();
        var payment = SamplePayment(invoice.InvoiceId, invoice.PatientId, Guid.NewGuid());
        Assert.True(await repo.TryInsertInvoiceAsync(invoice, CancellationToken.None));
        Assert.True(await repo.TryInsertPaymentAsync(payment, CancellationToken.None));
        Assert.False(await repo.TryInsertPaymentAsync(payment with { PaymentId = Guid.NewGuid() }, CancellationToken.None));
        Assert.NotNull(await repo.FindPaymentByOperationIdAsync(payment.OperationId, CancellationToken.None));
    }

    [Fact]
    public async Task BillingRepositoryEnforcesInvoiceCasAndAtomicSerialAllocation()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IBillingRepository>();
        var date = new DateOnly(2027, 1, 1);
        var serials = await Task.WhenAll(AllocateSerialAsync(provider, date), AllocateSerialAsync(provider, date), AllocateSerialAsync(provider, date));
        Assert.Equal(["JDC-SYN-20270101-0001", "JDC-SYN-20270101-0002", "JDC-SYN-20270101-0003"], serials.OrderBy(s => s, StringComparer.Ordinal).ToArray());
        var invoice = SampleInvoice();
        Assert.True(await repo.TryInsertInvoiceAsync(invoice, CancellationToken.None));
        Assert.True(await repo.TryUpdateInvoiceAsync(invoice with { SerialNumber = serials[0], Status = InvoiceStatus.Issued, IssuedUtc = Now, RowVersion = 2 }, 1, CancellationToken.None));
        Assert.False(await repo.TryUpdateInvoiceAsync(invoice with { RowVersion = 2 }, 1, CancellationToken.None));
    }

    [Fact]
    public async Task BillingRepositoryDecidesPendingAdjustmentOnce()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IBillingRepository>();
        var invoice = SampleInvoice();
        var adjustment = SampleAdjustment(invoice.InvoiceId);
        Assert.True(await repo.TryInsertInvoiceAsync(invoice, CancellationToken.None));
        Assert.True(await repo.TryInsertAdjustmentAsync(adjustment, CancellationToken.None));
        Assert.True(await repo.TryDecideAdjustmentAsync(adjustment.AdjustmentId, BillingAdjustmentStatus.Approved, Guid.NewGuid(), Now, "Approved", CancellationToken.None));
        Assert.False(await repo.TryDecideAdjustmentAsync(adjustment.AdjustmentId, BillingAdjustmentStatus.Rejected, Guid.NewGuid(), Now, "Late reject", CancellationToken.None));
    }

    [Fact]
    public async Task RuntimeRoleCannotDeleteClinicalOrBillingRecords()
    {
        await using var connection = new NpgsqlConnection(RuntimeConnectionString());
        await connection.OpenAsync();
        await AssertDeleteDeniedAsync(connection, "DELETE FROM clinical.medical_history;");
        await AssertDeleteDeniedAsync(connection, "DELETE FROM clinical.dental_chart;");
        await AssertDeleteDeniedAsync(connection, "DELETE FROM clinical.clinical_visit;");
        await AssertDeleteDeniedAsync(connection, "DELETE FROM clinical.treatment_plan;");
        await AssertDeleteDeniedAsync(connection, "DELETE FROM clinical.clinical_image;");
        await AssertDeleteDeniedAsync(connection, "DELETE FROM billing.invoice;");
        await AssertDeleteDeniedAsync(connection, "DELETE FROM billing.payment;");
        await AssertDeleteDeniedAsync(connection, "DELETE FROM billing.billing_adjustment;");
    }

    private static async Task<string> AllocateSerialAsync(ServiceProvider provider, DateOnly date)
    {
        using var scope = provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IBillingRepository>().AllocateNextInvoiceSerialAsync(date, CancellationToken.None);
    }

    private static async Task AssertDeleteDeniedAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
        Assert.Equal("42501", ex.SqlState);
    }

    private async Task<long> ReadCountAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_container.GetConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
    }

    private ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddJanakiInfrastructure(RuntimeConnectionString());
        return services.BuildServiceProvider();
    }

    private string RuntimeConnectionString() => new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
    {
        Username = "janaki_clinic_app",
        Password = "synthetic-clinic-app-pw"
    }.ConnectionString;

    private static MedicalHistoryEntryRecord SampleHistory(Guid patientId) => new(
        Guid.NewGuid(), patientId, ClinicalHistoryCategory.Allergies, ClinicalHistoryStatus.NoneReported,
        "No known allergies", "synthetic", null, null, null, Guid.NewGuid(), Now);

    private static DentalChartEntryRecord SampleChart(Guid patientId) => new(
        Guid.NewGuid(), patientId, 16, false, "occlusal", ChartFindingKind.Observed, "Caries", "Synthetic note", null, null, Guid.NewGuid(), Now);

    private static ClinicalVisitRecord SampleVisit(Guid patientId) => new(
        Guid.NewGuid(), patientId, null, ClinicalVisitStatus.Draft, "Synthetic diagnosis", "Synthetic treatment", "Synthetic notes", null, null, null, null, Guid.NewGuid(), Now, null, 1);

    private static TreatmentPlanRecord SamplePlan(Guid patientId) => new(
        Guid.NewGuid(), patientId, "Synthetic Plan",
        [new TreatmentPlanStepRecord(Guid.NewGuid(), 1, null, 16, "Composite filling", 1500.00m, TreatmentPlanStepStatus.Planned, null, Now)],
        Guid.NewGuid(), Now, 1);

    private static ClinicalImageMetadataRecord SampleImage(Guid patientId) => new(
        Guid.NewGuid(), patientId, null, "periapical", "image/png", 1024, new string('a', 64), false, "synthetic://img-1", null, Guid.NewGuid(), Now);

    private static InvoiceRecord SampleInvoice() => new(
        Guid.NewGuid(), Guid.NewGuid(), null, null, InvoiceStatus.Draft,
        [new InvoiceLineItemRecord(Guid.NewGuid(), null, "Consultation", 1, 500.00m, 500.00m)],
        500.00m, 0.00m, 500.00m, "Synthetic invoice", Guid.NewGuid(), Now, null, 1);

    private static PaymentRecord SamplePayment(Guid invoiceId, Guid patientId, Guid operationId) => new(
        Guid.NewGuid(), operationId, new string('b', 64), invoiceId, patientId, PaymentMethod.Cash,
        500.00m, PaymentStatus.Accepted, false, "SYN-REF-1", null, null, Guid.NewGuid(), Now, Guid.NewGuid(), Now);

    private static BillingAdjustmentRecord SampleAdjustment(Guid invoiceId) => new(
        Guid.NewGuid(), invoiceId, null, BillingAdjustmentType.Discount, 50.00m,
        "Synthetic discount", BillingAdjustmentStatus.PendingApproval, Guid.NewGuid(), Now, null, null, null);
}
