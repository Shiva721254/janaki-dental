using Janaki.Clinic.UI.Components;
using Janaki.Contracts;

namespace Janaki.Clinic.Client;

internal sealed class ClinicMvpSyntheticStore
{
    internal static readonly Guid MakerActorId = Guid.Parse("11111111-1111-4111-8111-111111111101");
    internal static readonly Guid CheckerActorId = Guid.Parse("22222222-2222-4222-8222-222222222202");
    internal static readonly DateOnly DefaultClinicDate = new(2027, 1, 1);

    private static readonly DateTimeOffset BaseUtc = new(2027, 1, 1, 4, 15, 0, TimeSpan.Zero);
    private static readonly Guid PatientAId = Guid.Parse("aaaaaaaa-0001-4000-8000-000000000001");
    private static readonly Guid PatientBId = Guid.Parse("aaaaaaaa-0002-4000-8000-000000000002");
    private static readonly Guid PatientCId = Guid.Parse("aaaaaaaa-0003-4000-8000-000000000003");
    private static readonly Guid VisitA1Id = Guid.Parse("bbbbbbbb-0001-4000-8000-000000000001");
    private static readonly Guid InvoiceA1Id = Guid.Parse("cccccccc-0001-4000-8000-000000000001");

    private int serialCounter = 1;

    internal List<PatientDetailsDto> Patients { get; } = [];
    internal List<AppointmentDto> Appointments { get; } = [];
    internal List<AppointmentManagerPanel.PublicVisitRequestDraft> VisitRequests { get; } = [];
    internal List<MedicalHistoryEntryDto> MedicalHistory { get; } = [];
    internal List<DentalChartEntryDto> DentalChart { get; } = [];
    internal List<ClinicalVisitDto> Visits { get; } = [];
    internal List<TreatmentPlanDto> TreatmentPlans { get; } = [];
    internal List<ClinicalImageMetadataDto> Images { get; } = [];
    internal List<InvoiceDto> Invoices { get; } = [];
    internal List<PaymentDto> Payments { get; } = [];
    internal List<BillingAdjustmentDto> Adjustments { get; } = [];

    internal ClinicMvpSyntheticStore()
    {
        SeedPatientsAndAppointments();
        SeedVisitRequests();
        SeedClinicalRecords();
        SeedBillingRecords();
    }

    private void SeedVisitRequests()
    {
        VisitRequests.Add(new(Guid.Parse("ffffffff-0001-4000-8000-000000000001"), "Pratiksha Adhikari (Synthetic Inquiry)", "+977-9800000211", "Afternoon NPT", DefaultClinicDate, new(13, 30), 45, "Scaling & Oral Prophylaxis", "Synthetic website inquiry: prefers afternoon chair slot after 13:00 NPT."));
        VisitRequests.Add(new(Guid.Parse("ffffffff-0002-4000-8000-000000000002"), "Rohan Maharjan (Synthetic Inquiry)", "+977-9800000212", "Morning NPT", DefaultClinicDate, new(10, 0), 30, "Consultation & Dental Exam", "Synthetic website inquiry: tooth sensitivity check (overlaps Chair 1 at 10:00 NPT for conflict testing)."));
        VisitRequests.Add(new(Guid.Parse("ffffffff-0003-4000-8000-000000000003"), "Sunita Karki (Synthetic Inquiry)", "+977-9800000213", "Next-day Morning NPT", DefaultClinicDate.AddDays(1), new(10, 30), 60, "Root Canal Therapy", "Synthetic website inquiry: follow-up molar evaluation."));
    }

    private void SeedPatientsAndAppointments()
    {
        Patients.Add(new(PatientAId, "JDC-SYN-001", "Aarav Shrestha (Synthetic)", "+977-9800000101", new(1992, 4, 12), "Synthetic demo patient", true, 1, BaseUtc, BaseUtc));
        Patients.Add(new(PatientBId, "JDC-SYN-002", "Sita Gurung (Synthetic)", "+977-9800000102", new(1986, 9, 24), "Synthetic demo patient", true, 1, BaseUtc, BaseUtc));
        Patients.Add(new(PatientCId, "JDC-SYN-003", "Bikash Thapa (Synthetic)", "+977-9800000103", new(2018, 2, 10), "Synthetic pediatric demo patient", true, 1, BaseUtc, BaseUtc));
        Appointments.Add(new(Guid.Parse("dddddddd-0001-4000-8000-000000000001"), PatientAId, MakerActorId, null, 1, BaseUtc, BaseUtc.AddMinutes(45), AppointmentStatus.Scheduled, 1));
        Appointments.Add(new(Guid.Parse("dddddddd-0002-4000-8000-000000000002"), PatientBId, CheckerActorId, null, 2, BaseUtc.AddHours(1), BaseUtc.AddHours(1).AddMinutes(30), AppointmentStatus.Completed, 1));
        Appointments.Add(new(Guid.Parse("dddddddd-0003-4000-8000-000000000003"), PatientCId, MakerActorId, null, 1, BaseUtc.AddHours(2), BaseUtc.AddHours(2).AddMinutes(30), AppointmentStatus.Scheduled, 1));
    }

    private void SeedClinicalRecords()
    {
        SeedMedicalHistory();
        SeedChartAndVisits();
        SeedPlansAndImages();
    }

    private void SeedMedicalHistory()
    {
        MedicalHistory.Add(new(Guid.NewGuid(), PatientAId, ClinicalHistoryCategory.Allergies, ClinicalHistoryStatus.Present, "Mild penicillin rash reported in childhood", "Patient intake", new(2026, 12, 30), null, null, MakerActorId, BaseUtc));
        MedicalHistory.Add(new(Guid.NewGuid(), PatientAId, ClinicalHistoryCategory.MedicalConditions, ClinicalHistoryStatus.NoneReported, "No systemic conditions reported", "Patient intake", new(2026, 12, 30), null, null, MakerActorId, BaseUtc));
        MedicalHistory.Add(new(Guid.NewGuid(), PatientAId, ClinicalHistoryCategory.Medications, ClinicalHistoryStatus.Unknown, "Takes herbal supplement; exact formulation unknown", "Patient intake", new(2026, 12, 30), "Patient did not bring packaging", null, MakerActorId, BaseUtc));
        MedicalHistory.Add(new(Guid.NewGuid(), PatientAId, ClinicalHistoryCategory.ChiefComplaint, ClinicalHistoryStatus.Present, "Cold sensitivity on upper right molar (tooth 16)", "Chairside triage", new(2027, 1, 1), null, null, MakerActorId, BaseUtc));
    }

    private void SeedChartAndVisits()
    {
        var origEntry = Guid.Parse("eeeeeeee-0001-4000-8000-000000000001");
        DentalChart.Add(new(origEntry, PatientAId, 16, false, "O", ChartFindingKind.Observed, "Occlusal caries (initial)", "Radiolucency noted", null, null, MakerActorId, BaseUtc.AddMinutes(-30)));
        DentalChart.Add(new(Guid.NewGuid(), PatientAId, 16, false, "O", ChartFindingKind.Observed, "Deep occlusal caries approaching dentin", "Updated after bitewing review", origEntry, "Depth clarified after radiograph", MakerActorId, BaseUtc.AddMinutes(-15)));
        DentalChart.Add(new(Guid.NewGuid(), PatientAId, 26, false, "M", ChartFindingKind.Completed, "Composite restoration", "Intact margins", null, null, MakerActorId, BaseUtc.AddMinutes(-10)));
        DentalChart.Add(new(Guid.NewGuid(), PatientAId, 48, false, "Full", ChartFindingKind.Absent, "Extracted previously", "Healed ridge", null, null, MakerActorId, BaseUtc.AddMinutes(-5)));
        DentalChart.Add(new(Guid.NewGuid(), PatientCId, 55, true, "O", ChartFindingKind.Observed, "Primary molar pit caries", "Synthetic pediatric chart sample", null, null, MakerActorId, BaseUtc));
        Visits.Add(new(VisitA1Id, PatientAId, Appointments[0].AppointmentId, ClinicalVisitStatus.Finalized, "Deep occlusal caries tooth 16", "Excavation and temporary dressing placed", "Patient tolerated procedure well. Follow-up for permanent restoration.", "Legacy Paper Register Vol-2 Pg-09", new(2026, 12, 20), null, null, MakerActorId, BaseUtc.AddDays(-1), BaseUtc.AddDays(-1).AddHours(1), 2));
        Visits.Add(new(Guid.NewGuid(), PatientAId, null, ClinicalVisitStatus.Draft, "Follow-up evaluation tooth 16", "Planned composite restoration", "Draft awaiting dentist finalization.", null, null, null, null, MakerActorId, BaseUtc, null, 1));
    }

    private void SeedPlansAndImages()
    {
        var steps = new TreatmentPlanStepRecord[]
        {
            new(Guid.NewGuid(), 1, null, 16, "Scaling & oral prophylaxis", 1500.00m, TreatmentPlanStepStatus.Completed, "Completed on visit 1", BaseUtc),
            new(Guid.NewGuid(), 2, null, 16, "Root canal therapy (molar)", 5500.00m, TreatmentPlanStepStatus.InProgress, "Access & dressing done", BaseUtc),
            new(Guid.NewGuid(), 3, null, 16, "Zirconia crown placement", 2000.00m, TreatmentPlanStepStatus.Planned, null, BaseUtc)
        };
        TreatmentPlans.Add(new(Guid.NewGuid(), PatientAId, "Tooth 16 Restorative Care Plan", steps, 1, 3, 9000.00m, MakerActorId, BaseUtc, 1));
        Images.Add(new(Guid.NewGuid(), PatientAId, VisitA1Id, "RVG Bitewing", "image/png", 248320, "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08", true, "synthetic/patients/p001/rvg-tooth16.png", null, MakerActorId, BaseUtc));
    }

    private void SeedBillingRecords()
    {
        var lines = new InvoiceLineItemRecord[]
        {
            new(Guid.NewGuid(), null, "Scaling & Polishing", 1, 1500.00m, 1500.00m),
            new(Guid.NewGuid(), null, "Root Canal Therapy — Tooth 16", 1, 5500.00m, 5500.00m),
            new(Guid.NewGuid(), null, "Diagnostic RVG & Crown Prep", 1, 2000.00m, 2000.00m)
        };
        Invoices.Add(new(InvoiceA1Id, PatientAId, VisitA1Id, "JDC-2027-0001", InvoiceStatus.Issued, lines, 9000.00m, 0m, 9000.00m, 4000.00m, 3000.00m, 5000.00m, false, "Synthetic NPR 9,000 demo bill", MakerActorId, BaseUtc, BaseUtc, 2));
        Payments.Add(new(Guid.NewGuid(), Guid.NewGuid(), InvoiceA1Id, PatientAId, PaymentMethod.Cash, 4000.00m, PaymentStatus.Accepted, false, "CASH-001", "Front Desk Cashbox", "Counted at counter", MakerActorId, BaseUtc, MakerActorId, BaseUtc));
        Payments.Add(new(Guid.NewGuid(), Guid.NewGuid(), InvoiceA1Id, PatientAId, PaymentMethod.NepalQr, 3000.00m, PaymentStatus.Pending, false, "FONEPAY-SYN-7741", "Clinic Counter QR", "Awaiting settlement verification", MakerActorId, BaseUtc.AddMinutes(5), null, null));
        Adjustments.Add(new(Guid.NewGuid(), InvoiceA1Id, null, BillingAdjustmentType.Discount, 500.00m, "Follow-up package courtesy discount", BillingAdjustmentStatus.PendingApproval, MakerActorId, BaseUtc.AddMinutes(10), null, null, null));
    }

    internal (PatientDetailsDto? Patient, string? Error) CreatePatient(CreatePatientRequest req)
    {
        var clinicNo = req.ClinicNumber.Trim();
        if (Patients.Any(p => string.Equals(p.ClinicNumber, clinicNo, StringComparison.OrdinalIgnoreCase)))
            return (null, $"Duplicate clinic number '{clinicNo}'.");
        var now = DateTimeOffset.UtcNow;
        var dto = new PatientDetailsDto(req.PatientId, clinicNo, req.Demographics.FullName.Trim(), req.Demographics.Phone, req.Demographics.DateOfBirth, req.Demographics.NotesNonClinical ?? string.Empty, true, 1, now, now);
        Patients.Add(dto);
        return (dto, null);
    }

    internal (PatientDetailsDto? Patient, string? Error) UpdatePatient(Guid patientId, UpdatePatientRequest req)
    {
        var idx = Patients.FindIndex(p => p.PatientId == patientId);
        if (idx < 0) return (null, "Patient not found.");
        var cur = Patients[idx];
        if (cur.RowVersion != req.ExpectedRowVersion) return (null, "Version conflict: reload patient before saving.");
        var updated = cur with { FullName = req.Demographics.FullName.Trim(), Phone = req.Demographics.Phone, DateOfBirth = req.Demographics.DateOfBirth, NotesNonClinical = req.Demographics.NotesNonClinical ?? string.Empty, RowVersion = cur.RowVersion + 1, UpdatedUtc = DateTimeOffset.UtcNow };
        Patients[idx] = updated;
        return (updated, null);
    }

    internal (AppointmentDto? Appointment, string? Error) CreateAppointment(CreateAppointmentRequest req)
    {
        if (req.Slot.EndUtc <= req.Slot.StartUtc || req.Slot.ChairNumber is < 1 or > 3)
            return (null, "Invalid chair number or time window.");
        if (HasChairOverlap(req.Slot.ChairNumber, req.Slot.StartUtc, req.Slot.EndUtc, null))
            return (null, $"Chair {req.Slot.ChairNumber} already has an overlapping scheduled appointment.");
        var dto = new AppointmentDto(req.AppointmentId, req.PatientId, req.Slot.DentistAccountId, req.Slot.TreatmentId, req.Slot.ChairNumber, req.Slot.StartUtc, req.Slot.EndUtc, AppointmentStatus.Scheduled, 1);
        Appointments.Add(dto);
        return (dto, null);
    }

    internal (AppointmentDto? Appointment, string? Error) RescheduleAppointment(Guid appointmentId, RescheduleAppointmentRequest req)
    {
        var idx = Appointments.FindIndex(a => a.AppointmentId == appointmentId);
        if (idx < 0) return (null, "Appointment not found.");
        var err = ValidateReschedule(Appointments[idx], req);
        if (err is not null) return (null, err);
        var cur = Appointments[idx];
        var updated = cur with { DentistAccountId = req.Slot.DentistAccountId, TreatmentId = req.Slot.TreatmentId, ChairNumber = req.Slot.ChairNumber, StartUtc = req.Slot.StartUtc, EndUtc = req.Slot.EndUtc, RowVersion = cur.RowVersion + 1 };
        Appointments[idx] = updated;
        return (updated, null);
    }

    internal (AppointmentDto? Appointment, string? Error) ChangeAppointmentStatus(Guid appointmentId, ChangeAppointmentStatusRequest req)
    {
        var idx = Appointments.FindIndex(a => a.AppointmentId == appointmentId);
        if (idx < 0) return (null, "Appointment not found.");
        var cur = Appointments[idx];
        if (cur.RowVersion != req.ExpectedRowVersion) return (null, "Version conflict: reload appointments first.");
        var updated = cur with { Status = req.Status, RowVersion = cur.RowVersion + 1 };
        Appointments[idx] = updated;
        return (updated, null);
    }

    private string? ValidateReschedule(AppointmentDto cur, RescheduleAppointmentRequest req)
    {
        if (cur.RowVersion != req.ExpectedRowVersion) return "Version conflict: reload appointments before rescheduling.";
        if (cur.Status != AppointmentStatus.Scheduled) return "Only scheduled appointments can be rescheduled.";
        if (req.Slot.EndUtc <= req.Slot.StartUtc || req.Slot.ChairNumber is < 1 or > 3) return "Invalid chair number or time window.";
        if (HasChairOverlap(req.Slot.ChairNumber, req.Slot.StartUtc, req.Slot.EndUtc, cur.AppointmentId)) return $"Chair {req.Slot.ChairNumber} already has an overlapping scheduled appointment.";
        return null;
    }

    private bool HasChairOverlap(int chair, DateTimeOffset startUtc, DateTimeOffset endUtc, Guid? excludeId) =>
        Appointments.Any(a => a.AppointmentId != excludeId
            && a.Status == AppointmentStatus.Scheduled
            && a.ChairNumber == chair
            && startUtc < a.EndUtc
            && endUtc > a.StartUtc);

    internal MedicalHistoryEntryDto AddMedicalHistory(RecordMedicalHistoryRequest req, Guid actorId)
    {
        var dto = new MedicalHistoryEntryDto(req.EntryId, req.PatientId, req.Category, req.Status, req.Summary,
            req.Source, req.ObservedDate, req.ReasonIfUnknown, req.ReconcilesEntryId, actorId, DateTimeOffset.UtcNow);
        MedicalHistory.Add(dto);
        return dto;
    }

    internal DentalChartEntryDto AddDentalChart(RecordDentalChartEntryRequest req, Guid actorId)
    {
        var isPrimary = req.FdiToothNumber >= 51 && req.FdiToothNumber <= 85;
        var dto = new DentalChartEntryDto(req.EntryId, req.PatientId, req.FdiToothNumber, isPrimary, req.Surface,
            req.FindingKind, req.FindingLabel, req.Notes, req.CorrectsEntryId, req.CorrectionReason, actorId, DateTimeOffset.UtcNow);
        DentalChart.Add(dto);
        return dto;
    }

    internal ClinicalVisitDto AddVisit(CreateClinicalVisitRequest req, Guid actorId)
    {
        var dto = new ClinicalVisitDto(req.VisitId, req.PatientId, req.AppointmentId, ClinicalVisitStatus.Draft,
            req.Diagnosis, req.TreatmentSummary, req.ClinicalNotes, req.PaperProvenance, req.PaperRecordedDate,
            null, null, actorId, DateTimeOffset.UtcNow, null, 1);
        Visits.Add(dto);
        return dto;
    }

    internal bool FinalizeVisit(Guid visitId)
    {
        var idx = Visits.FindIndex(v => v.VisitId == visitId && v.Status == ClinicalVisitStatus.Draft);
        if (idx < 0) return false;
        var cur = Visits[idx];
        Visits[idx] = cur with { Status = ClinicalVisitStatus.Finalized, FinalizedUtc = DateTimeOffset.UtcNow, RowVersion = cur.RowVersion + 1 };
        return true;
    }

    internal ClinicalVisitDto? AppendAmendment(Guid visitId, AppendVisitAmendmentRequest req, Guid actorId)
    {
        var orig = Visits.FirstOrDefault(v => v.VisitId == visitId);
        if (orig is null) return null;
        var dto = new ClinicalVisitDto(req.AmendmentId, orig.PatientId, orig.AppointmentId, ClinicalVisitStatus.Finalized,
            req.Diagnosis, req.TreatmentSummary, req.ClinicalNotes, orig.PaperProvenance, orig.PaperRecordedDate,
            visitId, req.Reason, actorId, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 1);
        Visits.Add(dto);
        return dto;
    }

    internal TreatmentPlanDto AddTreatmentPlan(CreateTreatmentPlanRequest req, Guid actorId)
    {
        var steps = req.Steps.Select(s => new TreatmentPlanStepRecord(s.StepId, s.SequenceOrder, s.TreatmentId,
            s.FdiToothNumber, s.Description, s.EstimatedFeeNpr, TreatmentPlanStepStatus.Planned, null, DateTimeOffset.UtcNow)).ToArray();
        var dto = new TreatmentPlanDto(req.PlanId, req.PatientId, req.Title, steps, 0, steps.Length,
            steps.Sum(s => s.EstimatedFeeNpr), actorId, DateTimeOffset.UtcNow, 1);
        TreatmentPlans.Add(dto);
        return dto;
    }

    internal bool UpdatePlanStep(Guid planId, Guid stepId, UpdateTreatmentPlanStepRequest req)
    {
        var idx = TreatmentPlans.FindIndex(p => p.PlanId == planId);
        if (idx < 0) return false;
        var plan = TreatmentPlans[idx];
        var updated = plan.Steps.Select(s => s.StepId == stepId ? s with { Status = req.Status, Notes = req.Notes, UpdatedUtc = DateTimeOffset.UtcNow } : s).ToArray();
        var completed = updated.Count(s => s.Status == TreatmentPlanStepStatus.Completed);
        TreatmentPlans[idx] = plan with { Steps = updated, CompletedSteps = completed, RowVersion = plan.RowVersion + 1 };
        return true;
    }

    internal bool CorrectImageLink(Guid imageId, CorrectClinicalImageLinkRequest req)
    {
        var idx = Images.FindIndex(i => i.ImageId == imageId);
        if (idx < 0) return false;
        Images[idx] = Images[idx] with { VisitId = req.NewVisitId, LinkCorrectionReason = req.Reason };
        return true;
    }

    internal InvoiceDto CreateInvoice(CreateInvoiceRequest req, Guid actorId)
    {
        var lines = req.Lines.Select(l => new InvoiceLineItemRecord(l.LineId, l.TreatmentId, l.Description, l.Quantity, l.UnitPriceNpr, l.Quantity * l.UnitPriceNpr)).ToArray();
        var sub = lines.Sum(l => l.LineTotalNpr);
        var dto = new InvoiceDto(req.InvoiceId, req.PatientId, req.VisitId, null, InvoiceStatus.Draft, lines, sub, 0m, sub, 0m, 0m, sub, false, req.Notes, actorId, DateTimeOffset.UtcNow, null, 1);
        Invoices.Add(dto);
        return dto;
    }

    internal bool IssueInvoice(Guid invoiceId)
    {
        var idx = Invoices.FindIndex(i => i.InvoiceId == invoiceId && i.Status == InvoiceStatus.Draft);
        if (idx < 0) return false;
        var cur = Invoices[idx];
        serialCounter++;
        Invoices[idx] = cur with { Status = InvoiceStatus.Issued, SerialNumber = $"JDC-2027-{serialCounter:0000}", IssuedUtc = DateTimeOffset.UtcNow, RowVersion = cur.RowVersion + 1 };
        return true;
    }

    internal PaymentDto? RecordPayment(RecordPaymentRequest req, Guid actorId)
    {
        var inv = Invoices.FirstOrDefault(i => i.InvoiceId == req.InvoiceId && i.Status == InvoiceStatus.Issued);
        if (inv is null) return null;
        var isCash = req.Method == PaymentMethod.Cash;
        var overpay = inv.AcceptedPaidNpr + inv.PendingClaimedNpr + req.AmountNpr > inv.NetTotalNpr;
        var status = isCash && !overpay ? PaymentStatus.Accepted : PaymentStatus.Pending;
        var pay = new PaymentDto(req.PaymentId, req.OperationId, req.InvoiceId, inv.PatientId, req.Method, req.AmountNpr, status, overpay, req.Reference, req.DestinationLabel, req.EvidenceNote, actorId, DateTimeOffset.UtcNow, status == PaymentStatus.Accepted ? actorId : null, status == PaymentStatus.Accepted ? DateTimeOffset.UtcNow : null);
        Payments.Add(pay);
        RecalculateInvoice(inv.InvoiceId);
        return pay;
    }

    internal bool ReconcilePayment(Guid paymentId, ReconcilePaymentRequest req, Guid actorId)
    {
        var idx = Payments.FindIndex(p => p.PaymentId == paymentId && p.Status == PaymentStatus.Pending);
        if (idx < 0) return false;
        var cur = Payments[idx];
        Payments[idx] = cur with { Status = req.Accept ? PaymentStatus.Accepted : PaymentStatus.Rejected, EvidenceNote = req.Note, ReconciledByAccountId = actorId, ReconciledUtc = DateTimeOffset.UtcNow };
        RecalculateInvoice(cur.InvoiceId);
        return true;
    }

    internal BillingAdjustmentDto RequestAdjustment(RequestBillingAdjustmentRequest req, Guid actorId)
    {
        var dto = new BillingAdjustmentDto(req.AdjustmentId, req.InvoiceId, req.TargetPaymentId, req.AdjustmentType, req.AmountNpr, req.Reason, BillingAdjustmentStatus.PendingApproval, actorId, DateTimeOffset.UtcNow, null, null, null);
        Adjustments.Add(dto);
        return dto;
    }

    internal string? DecideAdjustment(Guid adjustmentId, DecideBillingAdjustmentRequest req, Guid actorId)
    {
        var idx = Adjustments.FindIndex(a => a.AdjustmentId == adjustmentId && a.Status == BillingAdjustmentStatus.PendingApproval);
        if (idx < 0) return "Adjustment not found or already decided.";
        var cur = Adjustments[idx];
        if (cur.RequestedByAccountId == actorId) return "Maker-checker violation: requester cannot approve or reject their own request.";
        Adjustments[idx] = cur with { Status = req.Approve ? BillingAdjustmentStatus.Approved : BillingAdjustmentStatus.Rejected, DecidedByAccountId = actorId, DecidedUtc = DateTimeOffset.UtcNow, DecisionNote = req.DecisionNote };
        ApplyApprovedAdjustment(cur, req.Approve);
        return null;
    }

    private void ApplyApprovedAdjustment(BillingAdjustmentDto adj, bool approved)
    {
        if (!approved) return;
        if (adj.AdjustmentType == BillingAdjustmentType.VoidInvoice)
        {
            var idx = Invoices.FindIndex(i => i.InvoiceId == adj.InvoiceId);
            if (idx >= 0) Invoices[idx] = Invoices[idx] with { Status = InvoiceStatus.Voided };
        }
        RecalculateInvoice(adj.InvoiceId);
    }

    private void RecalculateInvoice(Guid invoiceId)
    {
        var idx = Invoices.FindIndex(i => i.InvoiceId == invoiceId);
        if (idx < 0) return;
        var inv = Invoices[idx];
        var disc = Adjustments.Where(a => a.InvoiceId == invoiceId && a.Status == BillingAdjustmentStatus.Approved && a.AdjustmentType == BillingAdjustmentType.Discount).Sum(a => a.AmountNpr);
        var net = Math.Max(0m, inv.SubtotalNpr - disc);
        var acc = Payments.Where(p => p.InvoiceId == invoiceId && p.Status == PaymentStatus.Accepted).Sum(p => p.AmountNpr);
        var pend = Payments.Where(p => p.InvoiceId == invoiceId && p.Status == PaymentStatus.Pending).Sum(p => p.AmountNpr);
        Invoices[idx] = inv with { DiscountTotalNpr = disc, NetTotalNpr = net, AcceptedPaidNpr = acc, PendingClaimedNpr = pend, ConfirmedDueNpr = Math.Max(0m, net - acc), HasOverpaymentHold = acc + pend > net };
    }
}
