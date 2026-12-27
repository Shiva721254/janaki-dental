using System.Globalization;
using Janaki.Contracts;

namespace Janaki.Modules.Access;

internal sealed class OfflineCopyService(IAccessAuthenticationPort authentication, IClinicTransactionScope transaction,
    IAppointmentOfflineReadPort appointments, IPatientOfflineReadPort patients, ITreatmentCatalogueApplicationPort catalogue,
    ISyncReceiptSigner signer, IActivityAuditPort audit, IClinicClock clock) : IOfflineCopyService
{
    public async Task<OfflineCopyDto> GetAsync(string sessionToken, CancellationToken ct)
    {
        var session = await authentication.ValidateSessionAsync(sessionToken, ct);
        try
        {
            RequireFreshSession(session);
            return await transaction.ExecuteAsync(token => ReadAsync(sessionToken, session, token), ct);
        }
        catch (UnauthorizedAccessException)
        {
            await RecordAsync(session.IsValid ? session.AccountId : null, "denied", ct);
            throw;
        }
    }

    private async Task<OfflineCopyDto> ReadAsync(string token, SessionValidationResult session, CancellationToken ct)
    {
        var keys = await signer.GetVerificationKeysAsync(ct);
        var now = clock.UtcNow;
        var today = DateOnly.FromDateTime(clock.ToClinicTime(now).DateTime);
        var actor = session.AccountId!.Value;
        var schedule = await appointments.ReadOfflineScheduleAsync(actor, today, ct);
        var demographics = await patients.ReadForOfflineAsync(actor, PatientIds(schedule), ct);
        var treatments = await catalogue.ListAsync(actor, true, ct);
        await VerifyUnchangedSessionAsync(token, session, ct);
        await RecordAsync(actor, "allowed", ct);
        return BuildCopy(session, now, today, demographics, schedule, treatments, keys);
    }

    private async Task VerifyUnchangedSessionAsync(string token, SessionValidationResult original, CancellationToken ct)
    {
        var current = await authentication.ValidateSessionAsync(token, ct);
        RequireFreshSession(current);
        if (current.SessionId != original.SessionId || current.AccountId != original.AccountId ||
            !string.Equals(current.DeviceId, original.DeviceId, StringComparison.Ordinal) ||
            current.MfaVerifiedUtc != original.MfaVerifiedUtc || !current.Roles.ToHashSet().SetEquals(original.Roles))
            throw new UnauthorizedAccessException("offline_copy_access_denied");
    }

    private void RequireFreshSession(SessionValidationResult session)
    {
        var now = clock.UtcNow;
        if (!session.IsValid || session.AccountId is null || session.AccountId == Guid.Empty || session.SessionId is null ||
            string.IsNullOrWhiteSpace(session.DeviceId) || session.Roles.Count == 0 || session.MfaVerifiedUtc is not DateTimeOffset auth ||
            auth > now || now - auth >= OfflineCopyPolicy.AuthenticationWindow)
            throw new UnauthorizedAccessException("offline_copy_access_denied");
    }

    private Task RecordAsync(Guid? actor, string outcome, CancellationToken ct) =>
        audit.RecordAsync(actor, "offline_copy.read", "offline_copy", Guid.NewGuid().ToString("D"), outcome, ct);

    private static Guid[] PatientIds(IReadOnlyList<AppointmentDto> schedule) => schedule
        .Where(row => row.Status != AppointmentStatus.Cancelled && row.Status != AppointmentStatus.NoShow)
        .Select(row => row.PatientId).Distinct().ToArray();

    private static OfflineCopyDto BuildCopy(SessionValidationResult session, DateTimeOffset now, DateOnly today,
        IReadOnlyList<PatientDetailsDto> demographics, IReadOnlyList<AppointmentDto> schedule,
        IReadOnlyList<TreatmentDetailDto> treatments, IReadOnlyList<SyncReceiptVerificationKey> keys)
    {
        if (treatments.Count > OfflineCopyPolicy.MaximumRecords) throw new OfflineCopyLimitException();
        var auth = session.MfaVerifiedUtc!.Value.ToUniversalTime();
        return new(session.AccountId!.Value, session.DeviceId!, session.Roles.Select(role => role.ToString()).Order(StringComparer.Ordinal).ToArray(),
            auth, auth.Add(OfflineCopyPolicy.AuthenticationWindow), now.ToUniversalTime(), today, today.AddDays(OfflineCopyPolicy.ScheduleDays),
            demographics.Select(MapPatient).ToArray(), schedule.Select(MapAppointment).ToArray(), treatments.Select(MapTreatment).ToArray(), keys);
    }

    private static OfflinePatientDto MapPatient(PatientDetailsDto row) => new(row.PatientId, row.ClinicNumber, row.FullName, row.Phone,
        row.DateOfBirth, row.NotesNonClinical, row.IsActive, row.RowVersion.ToString(CultureInfo.InvariantCulture));

    private static OfflineAppointmentDto MapAppointment(AppointmentDto row) => new(row.AppointmentId, row.PatientId, row.DentistAccountId,
        row.TreatmentId, row.ChairNumber, row.StartUtc, row.EndUtc, row.Status, row.RowVersion.ToString(CultureInfo.InvariantCulture));

    private static OfflineTreatmentDto MapTreatment(TreatmentDetailDto row) => new(row.TreatmentId, row.Code, row.Name,
        row.DefaultDurationMinutes, row.DefaultFeeNpr.ToString("F2", CultureInfo.InvariantCulture), row.IsActive, row.RowVersion.ToString(CultureInfo.InvariantCulture));
}
