using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace P00ProofServer;

// NON-PRODUCTION PROTOTYPE ONLY: in-memory synthetic store, hardcoded synthetic credentials,
// and unencrypted server-side recovery-key map. Does NOT prove PostgreSQL 18 constraints or production auth.
public sealed class SyntheticStore
{
    private readonly object _gate = new();
    private readonly List<SyntheticPatient> _patients = [];
    private readonly List<SyntheticAppointment> _appointments = [];
    private readonly List<SyntheticClinicalNote> _notes = [];
    private readonly Dictionary<Guid, SyntheticBill> _bills = new();
    private readonly Dictionary<Guid, (OperationReceipt Receipt, string PayloadHash)> _receipts = new();
    private readonly Dictionary<string, string> _recoveryKeys = new();
    private readonly HashSet<string> _blockedDevices = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<AuditEntry> _audit = [];
    private int _billSequence = 1000;

    public IReadOnlyList<StaffUser> Users { get; } =
    [
        new("u-rec1", "reception1", "Rec1-Synthetic-Pass!", "reception", ["reception"]),
        new("u-rec2", "reception2", "Rec2-Synthetic-Pass!", "reception", ["reception"]),
        new("u-den1", "dentist1", "Den1-Synthetic-Pass!", "dentist", ["reception", "clinical"]),
        new("u-ass1", "assistant1", "Ass1-Synthetic-Pass!", "assistant", ["reception", "clinical"]),
        new("u-adm1", "admin1", "Adm1-Synthetic-Pass!", "admin", ["reception"]),
        new("u-own1", "owner1", "Own1-Synthetic-Pass!", "owner", ["reception"])
    ];

    public SyntheticStore() => SeedSevenDaySyntheticData();

    public StaffUser? Authenticate(string username, string password) =>
        Users.FirstOrDefault(u =>
            u.Username.Equals(username, StringComparison.OrdinalIgnoreCase) &&
            u.Password == password);

    public StaffUser? FindUser(string username) =>
        Users.FirstOrDefault(u => u.Username.Equals(username, StringComparison.OrdinalIgnoreCase));

    public object GetOfflineCopy(StaffUser user)
    {
        lock (_gate) return BuildOfflineCopyPayload(user);
    }

    private object BuildOfflineCopyPayload(StaffUser user) => new
    {
        generatedUtc = DateTimeOffset.UtcNow,
        timezone = "Asia/Kathmandu",
        allowedParts = user.AllowedParts,
        reception = new { patients = _patients, appointments = _appointments, bills = _bills.Values.ToList() },
        clinical = user.AllowedParts.Contains("clinical") ? new { notes = _notes } : null
    };

    public OperationReceipt PutAppointment(Guid appointmentId, AppointmentWriteRequest req, StaffUser sender)
    {
        lock (_gate)
        {
            var hash = HashPayload(appointmentId, req);
            if (TryGetIdempotent(req.OperationId, hash, out var existing)) return existing;
            var clash = FindChairOverlap(appointmentId, req.ChairNumber, req.StartUtc, req.EndUtc);
            if (clash is not null) return RecordConflict(req.OperationId, appointmentId, clash);
            _appointments.Add(CreateAppointment(appointmentId, req));
            RecordAudit("APPOINTMENT_PUT", req.OfflineAuthor, sender.Username, appointmentId.ToString());
            return SaveReceipt(req.OperationId, hash, "accepted", appointmentId.ToString(), null, null);
        }
    }

    private static SyntheticAppointment CreateAppointment(Guid id, AppointmentWriteRequest req) =>
        new(id, req.PatientId, req.PatientName, req.ChairNumber, req.DentistName,
            req.StartUtc, req.EndUtc, req.TreatmentSummary, "confirmed", req.ExpectedVersion + 1);

    public OperationReceipt PutClinicalNote(Guid noteId, ClinicalNoteWriteRequest req, StaffUser sender)
    {
        lock (_gate)
        {
            var hash = HashPayload(noteId, req);
            if (TryGetIdempotent(req.OperationId, hash, out var existing)) return existing;

            var note = new SyntheticClinicalNote(
                noteId, req.PatientId, req.OfflineAuthor, req.AllergiesStatus,
                req.Diagnosis, req.NoteText, DateTimeOffset.UtcNow);
            _notes.Add(note);
            RecordAudit("CLINICAL_NOTE_PUT", req.OfflineAuthor, sender.Username, noteId.ToString());
            return SaveReceipt(req.OperationId, hash, "accepted", noteId.ToString(), null, null);
        }
    }

    public OperationReceipt PutPayment(Guid paymentId, PaymentWriteRequest req, StaffUser sender)
    {
        lock (_gate)
        {
            var hash = HashPayload(paymentId, req);
            if (TryGetIdempotent(req.OperationId, hash, out var existing)) return existing;

            var bill = GetOrCreateBill(req.BillId, req.PatientId);
            var paid = decimal.Round(bill.PaidNpr + req.AmountNpr, 2);
            var balance = decimal.Round(bill.TotalNpr - paid, 2);
            var updated = bill with { PaidNpr = paid, BalanceNpr = balance };
            _bills[bill.BillId] = updated;
            RecordAudit("PAYMENT_PUT", req.OfflineAuthor, sender.Username, updated.BillNumber);
            return SaveReceipt(req.OperationId, hash, "accepted", paymentId.ToString(), updated.BillNumber, balance);
        }
    }

    public void RegisterRecoveryKey(string deviceId, string part, string wrappedKey)
    {
        lock (_gate)
        {
            _recoveryKeys[$"{deviceId}:{part}"] = wrappedKey;
        }
    }

    public string? GetRecoveryKey(string deviceId, string part)
    {
        lock (_gate)
        {
            if (_blockedDevices.Contains(deviceId)) return null;
            return _recoveryKeys.TryGetValue($"{deviceId}:{part}", out var key) ? key : null;
        }
    }

    public void BlockDevice(string deviceId)
    {
        lock (_gate) { _blockedDevices.Add(deviceId); }
    }

    public bool IsDeviceBlocked(string deviceId)
    {
        lock (_gate) { return _blockedDevices.Contains(deviceId); }
    }

    public object GetStats()
    {
        lock (_gate)
        {
            return new
            {
                patients = _patients.Count,
                appointments = _appointments.Count,
                notes = _notes.Count,
                bills = _bills.Count,
                receipts = _receipts.Count,
                auditEntries = _audit.ToList()
            };
        }
    }

    private SyntheticAppointment? FindChairOverlap(Guid excludeId, int chair, DateTimeOffset start, DateTimeOffset end) =>
        _appointments.FirstOrDefault(a =>
            a.AppointmentId != excludeId &&
            a.ChairNumber == chair &&
            a.Status == "confirmed" &&
            a.StartUtc < end &&
            start < a.EndUtc);

    private static OperationReceipt RecordConflict(Guid opId, Guid apptId, SyntheticAppointment clash) =>
        new(opId, "conflict", apptId.ToString(), null, null, clash, false);

    private bool TryGetIdempotent(Guid opId, string payloadHash, out OperationReceipt receipt)
    {
        if (!_receipts.TryGetValue(opId, out var stored))
        {
            receipt = default!;
            return false;
        }
        receipt = stored.PayloadHash == payloadHash
            ? stored.Receipt with { IdempotentReplay = true }
            : new OperationReceipt(opId, "operation_id_payload_mismatch", stored.Receipt.ResourceId, null, null, null, false);
        return true;
    }

    private static string HashPayload(Guid resourceId, object payload)
    {
        var bytes = Encoding.UTF8.GetBytes($"{resourceId}:{JsonSerializer.Serialize(payload)}");
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    private OperationReceipt SaveReceipt(Guid opId, string hash, string state, string resId, string? billNo, decimal? balance)
    {
        var receipt = new OperationReceipt(opId, state, resId, billNo, balance, null, false);
        _receipts[opId] = (receipt, hash);
        return receipt;
    }

    private SyntheticBill GetOrCreateBill(Guid billId, Guid patientId)
    {
        if (_bills.TryGetValue(billId, out var existing)) return existing;
        var num = $"JDC-2026-{Interlocked.Increment(ref _billSequence)}";
        var created = new SyntheticBill(billId, num, patientId, 9000.00m, 0.00m, 9000.00m);
        _bills[billId] = created;
        return created;
    }

    private void RecordAudit(string action, string offlineAuthor, string transmitter, string resourceId) =>
        _audit.Add(new AuditEntry(Guid.NewGuid(), DateTimeOffset.UtcNow, action, offlineAuthor, transmitter, resourceId));

    private void SeedSevenDaySyntheticData()
    {
        var baseDay = new DateTimeOffset(2026, 12, 23, 3, 15, 0, TimeSpan.Zero); // 09:00 Asia/Kathmandu
        SeedPatients();
        for (var day = 0; day < 7; day++) SeedDayAppointments(baseDay.AddDays(day), day);
        SeedClinicalNotes(baseDay);
        SeedInitialBill();
    }

    private void SeedPatients()
    {
        for (var i = 1; i <= 200; i++)
        {
            var pid = Guid.Parse($"00000000-0000-0000-0000-{i:D12}");
            _patients.Add(new SyntheticPatient(pid, $"Test Patient {i:D3}", $"980000{i:D4}"));
        }
    }

    private void SeedDayAppointments(DateTimeOffset dayStart, int day)
    {
        for (var slot = 0; slot < 30; slot++)
        {
            var patient = _patients[(day * 30 + slot) % 200];
            var chair = (slot % 3) + 1;
            var start = dayStart.AddMinutes((slot / 3) * 30);
            _appointments.Add(new SyntheticAppointment(Guid.NewGuid(), patient.PatientId, patient.Name, chair,
                chair == 1 ? "Dr. Synthetic A" : "Dr. Synthetic B", start, start.AddMinutes(30), "Root canal, visit 1 of 3", "confirmed", 1));
        }
    }

    private void SeedClinicalNotes(DateTimeOffset baseDay)
    {
        for (var i = 0; i < 40; i++)
        {
            var p = _patients[i];
            _notes.Add(new SyntheticClinicalNote(Guid.NewGuid(), p.PatientId, "dentist1",
                i % 3 == 0 ? "Penicillin" : "Not asked", "Synthetic caries tooth 36",
                $"CONFIDENTIAL-CLINICAL-NOTE-SYNTHETIC-{i + 1:D3}", baseDay.AddHours(-i)));
        }
    }

    private void SeedInitialBill()
    {
        var testBillId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        _bills[testBillId] = new SyntheticBill(testBillId, "JDC-2026-0999", _patients[0].PatientId, 9000.00m, 0.00m, 9000.00m);
    }
}
