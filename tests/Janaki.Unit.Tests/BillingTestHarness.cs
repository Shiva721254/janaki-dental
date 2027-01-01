using System.Globalization;
using Janaki.Contracts;
using Janaki.Modules.Billing;
using Microsoft.Extensions.DependencyInjection;

namespace Janaki.Unit.Tests;

internal sealed class BillingTestHarness
{
    public static readonly DateTimeOffset FixedUtc = new(2027, 1, 1, 5, 0, 0, TimeSpan.Zero);
    public static readonly DateOnly ClinicDate = new(2027, 1, 1);

    public Guid ReceptionistId { get; } = Guid.NewGuid();
    public Guid AdminId { get; } = Guid.NewGuid();
    public Guid OwnerId { get; } = Guid.NewGuid();
    public Guid DentistId { get; } = Guid.NewGuid();
    public Guid DualRoleId { get; } = Guid.NewGuid();
    public Guid InactiveStaffId { get; } = Guid.NewGuid();
    public Guid PatientId { get; } = Guid.NewGuid();

    public InMemoryBillingRepo Repo { get; } = new();
    public StubAuditPort Audit { get; } = new();
    public StubAuthPort Auth { get; } = new();
    public FixedClinicClock Clock { get; } = new(FixedUtc);
    public IBillingManagementPort Port { get; }
    public IModuleDescriptor Descriptor { get; }

    public BillingTestHarness()
    {
        var services = new ServiceCollection();
        RegisterDependencies(services);
        var provider = services.BuildServiceProvider();
        Port = provider.GetRequiredService<IBillingManagementPort>();
        Descriptor = provider.GetRequiredService<IModuleDescriptor>();
    }

    public async Task<InvoiceDto> CreateAndIssueInvoiceAsync(decimal unitPriceNpr, int quantity = 1)
    {
        var line = new InvoiceLineItemInput(Guid.NewGuid(), null, "Synthetic Dental Care", quantity, unitPriceNpr);
        var created = await Port.CreateInvoiceAsync(
            ReceptionistId, new CreateInvoiceRequest(Guid.NewGuid(), PatientId, null, [line]), CancellationToken.None);
        var issued = await Port.IssueInvoiceAsync(
            ReceptionistId, created.Data!.InvoiceId, new IssueInvoiceRequest(1), CancellationToken.None);
        return issued.Data!;
    }

    private void RegisterDependencies(IServiceCollection services)
    {
        services.AddSingleton<IBillingRepository>(Repo);
        services.AddSingleton<IStaffAccountStore>(BuildStaffStore());
        services.AddSingleton<IAuthorizationPort>(new StubAuthorizationPort());
        services.AddSingleton<IAccessAuthenticationPort>(Auth);
        services.AddSingleton<IActivityAuditPort>(Audit);
        services.AddSingleton<IPatientSummaryPort>(new StubPatientPort(PatientId));
        services.AddSingleton<IClinicTransactionScope>(new PassThroughTransaction());
        services.AddSingleton<IClinicClock>(Clock);
        services.AddBillingModule();
    }

    private StubStaffStore BuildStaffStore() => new([
        MakeStaff(ReceptionistId, "rec", true, [ClinicRole.Receptionist]),
        MakeStaff(AdminId, "adm", true, [ClinicRole.Administrator]),
        MakeStaff(OwnerId, "own", true, [ClinicRole.Owner]),
        MakeStaff(DentistId, "den", true, [ClinicRole.Dentist]),
        MakeStaff(DualRoleId, "dual", true, [ClinicRole.Receptionist, ClinicRole.Administrator]),
        MakeStaff(InactiveStaffId, "off", false, [ClinicRole.Receptionist])
    ]);

    private static StaffAccountRecord MakeStaff(Guid id, string user, bool active, ClinicRole[] roles) =>
        new(id, user, user, "hash", "stamp", "totp", 0, active, 0, null, roles);
}

internal sealed class PassThroughTransaction : IClinicTransactionScope
{
    public Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken) => operation(cancellationToken);
}

internal sealed class FixedClinicClock(DateTimeOffset utcNow) : IClinicClock
{
    private static readonly TimeSpan NepalOffset = TimeSpan.FromMinutes(345);
    public DateTimeOffset UtcNow { get; set; } = utcNow;
    public string ClinicTimeZoneId => "Asia/Kathmandu";
    public DateTimeOffset ToClinicTime(DateTimeOffset utcInstant) => utcInstant.ToOffset(NepalOffset);
}

internal sealed class StubPatientPort(Guid activePatientId) : IPatientSummaryPort
{
    public Task<PatientSummaryDto?> FindAsync(Guid actorAccountId, Guid patientId, CancellationToken ct) =>
        Task.FromResult(patientId == activePatientId
            ? new PatientSummaryDto(patientId, "JDC-001", "Synthetic Patient", true)
            : null);

    public Task<PatientSummaryDto?> FindForBookingAsync(Guid actorAccountId, Guid patientId, CancellationToken ct) =>
        FindAsync(actorAccountId, patientId, ct);
}

internal sealed class StubAuditPort : IActivityAuditPort
{
    public List<ActivityAuditEntry> Entries { get; } = [];

    public Task RecordAsync(Guid? actor, string action, string resourceType, string resourceId, string outcome, CancellationToken ct)
    {
        Entries.Add(new ActivityAuditEntry(Guid.NewGuid(), DateTimeOffset.UtcNow, actor, null, action, resourceType, resourceId, outcome));
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ActivityAuditEntry>> GetRecentAsync(int limit, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ActivityAuditEntry>>(Entries.TakeLast(limit).ToArray());
}

internal sealed class StubAuthPort : IAccessAuthenticationPort
{
    public string ValidStepUpCode { get; set; } = "123456";

    public Task<bool> VerifyStepUpMfaAsync(Guid accountId, string mfaCode, CancellationToken ct) =>
        Task.FromResult(string.Equals(mfaCode, ValidStepUpCode, StringComparison.Ordinal));

    public Task<LoginResultDto> LoginAsync(LoginRequest request, string? existingSessionToken, CancellationToken ct) =>
        throw new NotSupportedException();
    public Task LogoutAsync(string? sessionToken, CancellationToken ct) => throw new NotSupportedException();
    public Task<SessionValidationResult> ValidateSessionAsync(string sessionToken, CancellationToken ct) =>
        throw new NotSupportedException();
}

internal sealed class StubAuthorizationPort : IAuthorizationPort
{
    public IReadOnlyCollection<string> ResolvePermissions(IReadOnlyCollection<ClinicRole> roles) =>
        roles.SelectMany(GetRolePermissions).Distinct(StringComparer.Ordinal).ToArray();

    public bool HasPermission(IReadOnlyCollection<ClinicRole> roles, string permission) =>
        ResolvePermissions(roles).Contains(permission, StringComparer.Ordinal);

    private static string[] GetRolePermissions(ClinicRole role) => role switch
    {
        ClinicRole.Receptionist => [ClinicPermissions.BillingPaymentWrite],
        ClinicRole.Administrator => [ClinicPermissions.BillingDiscountOrReversal],
        ClinicRole.Owner => [ClinicPermissions.BillingDiscountOrReversal, ClinicPermissions.ExportFull],
        _ => []
    };
}

internal sealed class StubStaffStore(IEnumerable<StaffAccountRecord> accounts) : IStaffAccountStore
{
    private readonly Dictionary<Guid, StaffAccountRecord> _map = accounts.ToDictionary(a => a.AccountId);

    public Task<StaffAccountRecord?> FindByIdAsync(Guid accountId, CancellationToken ct) =>
        Task.FromResult(_map.GetValueOrDefault(accountId));

    public Task<IReadOnlyList<BookableDentistDto>> ListActiveDentistsAsync(CancellationToken ct) => throw new NotSupportedException();

    public Task<bool> TryBootstrapInitialOwnerAndDeviceAsync(StaffAccountRecord o, IReadOnlyCollection<RecoveryCodeRecord> r,
        RegisteredDeviceRecord d, ActivityAuditEntry a, DateTimeOffset c, CancellationToken ct) => throw new NotSupportedException();
    public Task<StaffAccountRecord?> FindByUsernameAsync(string u, CancellationToken ct) => throw new NotSupportedException();
    public Task CreateAsync(StaffAccountRecord a, IReadOnlyCollection<RecoveryCodeRecord> r, CancellationToken ct) => throw new NotSupportedException();
    public Task<FailedAttemptOutcome> RecordFailedAttemptAsync(Guid id, int m, DateTimeOffset l, CancellationToken ct) => throw new NotSupportedException();
    public Task ResetFailedAttemptsAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
    public Task<bool> TryConsumeTotpStepAsync(Guid id, string s, long step, DateTimeOffset n, CancellationToken ct) => throw new NotSupportedException();
    public Task DeactivateAsync(Guid id, string s, DateTimeOffset r, CancellationToken ct) => throw new NotSupportedException();
    public Task UpdatePasswordAsync(Guid id, string h, string s, DateTimeOffset r, CancellationToken ct) => throw new NotSupportedException();
    public Task ResetMfaAtomicAsync(Guid id, string p, string s, IReadOnlyCollection<RecoveryCodeRecord> r, DateTimeOffset rv, CancellationToken ct) => throw new NotSupportedException();
    public Task ReplaceRolesAsync(Guid id, IReadOnlyCollection<ClinicRole> r, string s, DateTimeOffset rv, CancellationToken ct) => throw new NotSupportedException();
    public Task<bool> TryConsumeRecoveryCodeAsync(Guid id, string h, DateTimeOffset u, CancellationToken ct) => throw new NotSupportedException();
}

internal sealed class InMemoryBillingRepo : IBillingRepository
{
    private readonly Dictionary<Guid, InvoiceRecord> _invoices = [];
    private readonly Dictionary<Guid, PaymentRecord> _payments = [];
    private readonly Dictionary<Guid, BillingAdjustmentRecord> _adjustments = [];
    private int _serialCounter;

    public Task<InvoiceRecord?> FindInvoiceAsync(Guid invoiceId, CancellationToken ct) =>
        Task.FromResult(_invoices.GetValueOrDefault(invoiceId));

    public Task<InvoiceRecord?> FindInvoiceForUpdateAsync(Guid invoiceId, CancellationToken ct) => FindInvoiceAsync(invoiceId, ct);

    public Task<IReadOnlyList<InvoiceRecord>> ListInvoicesByPatientAsync(Guid patientId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<InvoiceRecord>>(_invoices.Values.Where(i => i.PatientId == patientId).ToArray());

    public Task<IReadOnlyList<InvoiceRecord>> ListInvoicesByDateAsync(DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<InvoiceRecord>>(
            _invoices.Values.Where(i => (i.IssuedUtc ?? i.CreatedUtc) >= startUtc && (i.IssuedUtc ?? i.CreatedUtc) < endUtc).ToArray());

    public Task<string> AllocateNextInvoiceSerialAsync(DateOnly clinicDate, CancellationToken ct)
    {
        var next = Interlocked.Increment(ref _serialCounter);
        var date = clinicDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var seq = next.ToString("D4", CultureInfo.InvariantCulture);
        return Task.FromResult($"JDC-{date}-{seq}");
    }

    public Task<bool> TryInsertInvoiceAsync(InvoiceRecord invoice, CancellationToken ct) =>
        Task.FromResult(_invoices.TryAdd(invoice.InvoiceId, invoice));

    public Task<bool> TryUpdateInvoiceAsync(InvoiceRecord invoice, long expectedRowVersion, CancellationToken ct)
    {
        if (!_invoices.TryGetValue(invoice.InvoiceId, out var current) || current.RowVersion != expectedRowVersion)
        {
            return Task.FromResult(false);
        }
        _invoices[invoice.InvoiceId] = invoice;
        return Task.FromResult(true);
    }

    public Task<PaymentRecord?> FindPaymentAsync(Guid paymentId, CancellationToken ct) =>
        Task.FromResult(ListPayments(p => p.PaymentId == paymentId).SingleOrDefault());

    public Task<PaymentRecord?> FindPaymentByOperationIdAsync(Guid operationId, CancellationToken ct) =>
        Task.FromResult(Array.Find(ListPayments(_ => true), p => p.OperationId == operationId));

    public Task<IReadOnlyList<PaymentRecord>> ListPaymentsByInvoiceAsync(Guid invoiceId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PaymentRecord>>(ListPayments(p => p.InvoiceId == invoiceId));

    public Task<IReadOnlyList<PaymentRecord>> ListPaymentsByInvoicesAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PaymentRecord>>(ListPayments(p => invoiceIds.Contains(p.InvoiceId)));

    public Task<IReadOnlyList<PaymentRecord>> ListPaymentsByRecordedDateAsync(DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PaymentRecord>>(ListPayments(p => p.RecordedUtc >= startUtc && p.RecordedUtc < endUtc
            && _invoices[p.InvoiceId].Status == InvoiceStatus.Issued));

    private PaymentRecord[] ListPayments(Func<PaymentRecord, bool> filter) =>
        _payments.Values.Where(filter).Select(p => p with { ReversedNpr = ReversedOf(p.PaymentId) }).ToArray();

    private decimal ReversedOf(Guid paymentId) => _adjustments.Values
        .Where(a => a.TargetPaymentId == paymentId && a.AdjustmentType == BillingAdjustmentType.Reversal && a.Status == BillingAdjustmentStatus.Approved)
        .Sum(a => a.AmountNpr);

    public Task<bool> TryInsertPaymentAsync(PaymentRecord payment, CancellationToken ct) =>
        Task.FromResult(_payments.TryAdd(payment.PaymentId, payment));

    public Task<bool> TryUpdatePaymentStatusAsync(
        Guid paymentId, string expectedStatus, string newStatus, Guid actorId, DateTimeOffset utcNow, string? note, CancellationToken ct)
    {
        if (!_payments.TryGetValue(paymentId, out var current) || current.Status != expectedStatus)
        {
            return Task.FromResult(false);
        }
        _payments[paymentId] = current with { Status = newStatus, ReconciledByAccountId = actorId, ReconciledUtc = utcNow };
        return Task.FromResult(true);
    }

    public Task<BillingAdjustmentRecord?> FindAdjustmentAsync(Guid adjustmentId, CancellationToken ct) =>
        Task.FromResult(_adjustments.GetValueOrDefault(adjustmentId));

    public Task<IReadOnlyList<BillingAdjustmentRecord>> ListAdjustmentsByInvoiceAsync(Guid invoiceId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<BillingAdjustmentRecord>>(_adjustments.Values.Where(a => a.InvoiceId == invoiceId).ToArray());

    public Task<bool> TryInsertAdjustmentAsync(BillingAdjustmentRecord adjustment, CancellationToken ct) =>
        Task.FromResult(_adjustments.TryAdd(adjustment.AdjustmentId, adjustment));

    public Task<bool> TryDecideAdjustmentAsync(
        Guid adjustmentId, string newStatus, Guid decidedBy, DateTimeOffset decidedUtc, string note, CancellationToken ct)
    {
        if (!_adjustments.TryGetValue(adjustmentId, out var current) || current.Status != BillingAdjustmentStatus.PendingApproval)
        {
            return Task.FromResult(false);
        }
        _adjustments[adjustmentId] = ApplyDecision(current, newStatus, decidedBy, decidedUtc, note);
        return Task.FromResult(true);
    }

    private static BillingAdjustmentRecord ApplyDecision(
        BillingAdjustmentRecord current, string status, Guid decidedBy, DateTimeOffset decidedUtc, string note) =>
        current with
        {
            Status = status,
            DecidedByAccountId = decidedBy,
            DecidedUtc = decidedUtc,
            DecisionNote = note
        };
}
