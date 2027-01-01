using Janaki.Contracts;

namespace Janaki.Infrastructure.Persistence;

internal sealed class InMemoryDemoTransactionScope : IClinicTransactionScope
{
    private readonly AsyncLocal<bool> _active = new();

    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        cancellationToken.ThrowIfCancellationRequested();
        _active.Value = true;
        try
        {
            return await operation(cancellationToken);
        }
        finally
        {
            _active.Value = false;
        }
    }

    public void RequireActive()
    {
        if (!_active.Value)
            throw new InvalidOperationException("An active clinic transaction is required.");
    }
}

internal sealed class InMemoryDemoPatientRepository(InMemoryDemoAppointmentRepository appointments)
    : IPatientRepository, IPatientAssignmentRepository
{
    private readonly object _sync = new();
    private readonly Dictionary<Guid, PatientRecord> _patients = [];

    public Task<PatientRecord?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        ExecuteLocked(() => _patients.GetValueOrDefault(id), cancellationToken);

    public Task<IReadOnlyList<PatientRecord>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ExecuteLocked<IReadOnlyList<PatientRecord>>(() =>
            _patients.Values.Where(p => ids.Contains(p.PatientId)).OrderBy(p => p.PatientId).ToArray(), cancellationToken);

    public Task<PatientRecord?> FindForBookingAsync(Guid id, CancellationToken cancellationToken) =>
        ExecuteLocked(() => _patients.GetValueOrDefault(id), cancellationToken);

    public Task<IReadOnlyList<PatientRecord>> SearchAsync(
        PatientSearchCriteria criteria,
        IReadOnlyCollection<Guid>? assignedIds,
        int limit,
        CancellationToken cancellationToken) =>
        ExecuteLocked<IReadOnlyList<PatientRecord>>(() =>
            _patients.Values
                .Where(p => MatchesSearch(p, criteria, assignedIds))
                .OrderBy(p => p.FullName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(p => p.PatientId)
                .Take(Math.Clamp(limit, 1, 50))
                .ToArray(), cancellationToken);

    public Task<bool> TryInsertAsync(PatientRecord patient, CancellationToken cancellationToken) =>
        ExecuteLocked(() => InsertLocked(patient), cancellationToken);

    public Task<bool> TryUpdateAsync(PatientRecord patient, long expectedRowVersion, CancellationToken cancellationToken) =>
        ExecuteLocked(() => UpdateLocked(patient, expectedRowVersion), cancellationToken);

    public Task<IReadOnlyCollection<Guid>> GetAssignedPatientIdsAsync(
        Guid dentistAccountId,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken) =>
        appointments.GetAssignedPatientIdsAsync(dentistAccountId, utcNow, cancellationToken);

    private bool InsertLocked(PatientRecord patient)
    {
        if (_patients.ContainsKey(patient.PatientId))
            return false;
        if (_patients.Values.Any(p => string.Equals(p.ClinicNumber, patient.ClinicNumber, StringComparison.OrdinalIgnoreCase)))
            return false;
        _patients[patient.PatientId] = patient;
        return true;
    }

    private bool UpdateLocked(PatientRecord patient, long expectedRowVersion)
    {
        if (!_patients.TryGetValue(patient.PatientId, out var current))
            return false;
        if (!current.IsActive || current.RowVersion != expectedRowVersion || patient.RowVersion != current.RowVersion + 1)
            return false;
        _patients[patient.PatientId] = patient;
        return true;
    }

    private static bool MatchesSearch(PatientRecord patient, PatientSearchCriteria criteria, IReadOnlyCollection<Guid>? assignedIds)
    {
        var nameMatches = criteria.NormalizedName is not null
            && string.Equals(patient.FullName, criteria.NormalizedName, StringComparison.OrdinalIgnoreCase);
        var phoneMatches = criteria.NormalizedPhone is not null
            && string.Equals(patient.Phone, criteria.NormalizedPhone, StringComparison.Ordinal);
        var assignmentMatches = assignedIds is null || assignedIds.Contains(patient.PatientId);
        return (criteria.IsListAll || nameMatches || phoneMatches) && assignmentMatches;
    }

    private Task<T> ExecuteLocked<T>(Func<T> action, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (_sync) return Task.FromResult(action());
    }
}

internal sealed class InMemoryDemoAppointmentRepository : IAppointmentRepository
{
    private readonly object _sync = new();
    private readonly Dictionary<Guid, AppointmentRecord> _appointments = [];

    public Task<AppointmentRecord?> FindAsync(Guid appointmentId, CancellationToken cancellationToken) =>
        ExecuteLocked(() => _appointments.GetValueOrDefault(appointmentId), cancellationToken);

    public Task<IReadOnlyList<AppointmentRecord>> ListAsync(
        DateTimeOffset startUtc,
        DateTimeOffset endUtc,
        Guid? dentistAccountId,
        CancellationToken cancellationToken,
        int? limit = null) =>
        ExecuteLocked<IReadOnlyList<AppointmentRecord>>(() => ListLocked(startUtc, endUtc, dentistAccountId, limit), cancellationToken);

    public Task<AppointmentWriteOutcome> TryInsertAsync(AppointmentRecord appointment, CancellationToken cancellationToken) =>
        ExecuteLocked(() => InsertLocked(appointment), cancellationToken);

    public Task<AppointmentWriteOutcome> TryUpdateAsync(
        AppointmentRecord appointment,
        long expectedRowVersion,
        CancellationToken cancellationToken) =>
        ExecuteLocked(() => UpdateLocked(appointment, expectedRowVersion), cancellationToken);

    internal Task<IReadOnlyCollection<Guid>> GetAssignedPatientIdsAsync(
        Guid dentistAccountId,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken) =>
        ExecuteLocked<IReadOnlyCollection<Guid>>(() =>
            _appointments.Values
                .Where(a => a.DentistAccountId == dentistAccountId && a.EndUtc >= utcNow && IsActiveChairStatus(a.Status))
                .Select(a => a.PatientId)
                .Distinct()
                .ToArray(), cancellationToken);

    private AppointmentRecord[] ListLocked(
        DateTimeOffset startUtc,
        DateTimeOffset endUtc,
        Guid? dentistAccountId,
        int? limit)
    {
        var query = _appointments.Values
            .Where(a => a.StartUtc < endUtc && a.EndUtc > startUtc && (dentistAccountId is null || a.DentistAccountId == dentistAccountId))
            .OrderBy(a => a.StartUtc)
            .ThenBy(a => a.ChairNumber)
            .ThenBy(a => a.AppointmentId);
        return limit.HasValue ? query.Take(limit.Value).ToArray() : query.ToArray();
    }

    private AppointmentWriteOutcome InsertLocked(AppointmentRecord appointment)
    {
        if (_appointments.ContainsKey(appointment.AppointmentId))
            return AppointmentWriteOutcome.VersionConflict;
        if (HasChairConflict(appointment, excludeId: null))
            return AppointmentWriteOutcome.ChairConflict;
        _appointments[appointment.AppointmentId] = appointment;
        return AppointmentWriteOutcome.Applied;
    }

    private AppointmentWriteOutcome UpdateLocked(AppointmentRecord appointment, long expectedRowVersion)
    {
        if (!_appointments.TryGetValue(appointment.AppointmentId, out var current) || !CanUpdate(current, appointment, expectedRowVersion))
            return AppointmentWriteOutcome.VersionConflict;
        if (HasChairConflict(appointment, excludeId: appointment.AppointmentId))
            return AppointmentWriteOutcome.ChairConflict;
        _appointments[appointment.AppointmentId] = appointment;
        return AppointmentWriteOutcome.Applied;
    }

    private static bool CanUpdate(AppointmentRecord current, AppointmentRecord updated, long expectedRowVersion) =>
        current.PatientId == updated.PatientId
        && current.RowVersion == expectedRowVersion
        && string.Equals(current.Status, AppointmentStatus.Scheduled, StringComparison.Ordinal)
        && updated.RowVersion == current.RowVersion + 1;

    private bool HasChairConflict(AppointmentRecord candidate, Guid? excludeId) =>
        IsActiveChairStatus(candidate.Status)
        && _appointments.Values.Any(existing =>
            existing.AppointmentId != excludeId
            && existing.ChairNumber == candidate.ChairNumber
            && IsActiveChairStatus(existing.Status)
            && candidate.StartUtc < existing.EndUtc
            && candidate.EndUtc > existing.StartUtc);

    private static bool IsActiveChairStatus(string status) =>
        !string.Equals(status, AppointmentStatus.Cancelled, StringComparison.Ordinal)
        && !string.Equals(status, AppointmentStatus.NoShow, StringComparison.Ordinal);

    private Task<T> ExecuteLocked<T>(Func<T> action, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (_sync) return Task.FromResult(action());
    }
}

internal sealed class InMemoryDemoTreatmentCatalogueStore : ITreatmentCatalogueStore
{
    private readonly object _sync = new();
    private readonly Dictionary<Guid, TreatmentRecord> _treatments = [];

    public Task<TreatmentRecord?> FindByIdAsync(Guid treatmentId, CancellationToken cancellationToken) =>
        ExecuteLocked(() => _treatments.GetValueOrDefault(treatmentId), cancellationToken);

    public Task<TreatmentRecord?> FindForBookingAsync(Guid treatmentId, CancellationToken cancellationToken) =>
        ExecuteLocked(() => _treatments.GetValueOrDefault(treatmentId), cancellationToken);

    public Task<TreatmentRecord?> FindByCodeAsync(string normalizedCode, CancellationToken cancellationToken) =>
        ExecuteLocked(() =>
            _treatments.Values.FirstOrDefault(t => string.Equals(t.Code, normalizedCode, StringComparison.Ordinal)), cancellationToken);

    public Task<IReadOnlyList<TreatmentRecord>> ListAsync(bool includeInactive, CancellationToken cancellationToken) =>
        ExecuteLocked<IReadOnlyList<TreatmentRecord>>(() =>
            _treatments.Values
                .Where(t => includeInactive || t.IsActive)
                .OrderBy(t => t.Code, StringComparer.Ordinal)
                .ToArray(), cancellationToken);

    public Task<TreatmentWriteOutcome> TryInsertAsync(TreatmentRecord record, CancellationToken cancellationToken) =>
        ExecuteLocked(() => InsertLocked(record), cancellationToken);

    public Task<TreatmentWriteOutcome> TryUpdateCompareAndSwapAsync(
        TreatmentRecord updated,
        long expectedRowVersion,
        CancellationToken cancellationToken) =>
        ExecuteLocked(() => UpdateLocked(updated, expectedRowVersion), cancellationToken);

    private TreatmentWriteOutcome InsertLocked(TreatmentRecord record)
    {
        if (_treatments.ContainsKey(record.TreatmentId) || _treatments.Values.Any(t => string.Equals(t.Code, record.Code, StringComparison.Ordinal)))
            return TreatmentWriteOutcome.DuplicateCode;
        _treatments[record.TreatmentId] = record;
        return TreatmentWriteOutcome.Applied;
    }

    private TreatmentWriteOutcome UpdateLocked(TreatmentRecord updated, long expectedRowVersion)
    {
        if (!_treatments.TryGetValue(updated.TreatmentId, out var current))
            return TreatmentWriteOutcome.NotFound;
        if (current.RowVersion != expectedRowVersion)
            return TreatmentWriteOutcome.ConcurrencyConflict;
        _treatments[updated.TreatmentId] = updated;
        return TreatmentWriteOutcome.Applied;
    }

    private Task<T> ExecuteLocked<T>(Func<T> action, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (_sync) return Task.FromResult(action());
    }
}
