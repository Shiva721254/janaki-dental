using Janaki.Contracts;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class ClinicalModuleTests
{
    [Fact]
    public async Task ModuleDescriptorRemainsRegisteredWithClinicalPort()
    {
        var h = new ClinicalTestHarness();
        var status = await h.Descriptor.GetStatusAsync(CancellationToken.None);
        Assert.Equal("Clinical", status.ModuleName);
        Assert.Equal("clinical", status.SchemaName);
        Assert.True(status.IsRegistered);
    }

    [Fact]
    public async Task ReceptionistIsDeniedClinicalReadAndWriteAndAudited()
    {
        var h = new ClinicalTestHarness();
        var req = MakeHistoryRequest(h.PatientId, ClinicalHistoryStatus.NoneReported, "");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            h.Sut.ListMedicalHistoryAsync(h.ReceptionistId, h.PatientId, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            h.Sut.RecordMedicalHistoryAsync(h.ReceptionistId, req, CancellationToken.None));
        Assert.Equal(2, h.Audit.Entries.Count(e => e.Outcome == "denied"));
    }

    [Fact]
    public async Task DentalAssistantCanReadClinicalButCannotWrite()
    {
        var h = new ClinicalTestHarness();
        var list = await h.Sut.ListDentalChartAsync(h.AssistantId, h.PatientId, CancellationToken.None);
        Assert.Empty(list);
        var req = MakeChartRequest(h.PatientId, 11, "M");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            h.Sut.RecordDentalChartEntryAsync(h.AssistantId, req, CancellationToken.None));
    }

    [Fact]
    public async Task InactiveDentistAndUnknownActorAreDenied()
    {
        var h = new ClinicalTestHarness();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            h.Sut.ListVisitsAsync(h.InactiveDentistId, h.PatientId, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            h.Sut.ListImagesAsync(Guid.NewGuid(), h.PatientId, CancellationToken.None));
    }

    [Theory]
    [InlineData(ClinicalHistoryStatus.NotAsked, "", null)]
    [InlineData(ClinicalHistoryStatus.Unknown, "", "Patient unsure")]
    [InlineData(ClinicalHistoryStatus.NoneReported, "", null)]
    [InlineData(ClinicalHistoryStatus.Present, "Penicillin allergy", null)]
    public async Task MedicalHistorySupportsAllStatusesAndReconciliation(string status, string summary, string? unknownReason)
    {
        var h = new ClinicalTestHarness();
        var first = await RecordHistoryAsync(h, h.PatientId, status, summary, unknownReason, null);
        Assert.Equal("accepted", first.Outcome);
        var reconciled = await RecordHistoryAsync(h, h.PatientId, ClinicalHistoryStatus.NoneReported, "Reconciled", null, first.Data!.EntryId);
        Assert.Equal("accepted", reconciled.Outcome);
        Assert.Equal(first.Data.EntryId, reconciled.Data!.ReconcilesEntryId);
    }

    [Fact]
    public async Task MedicalHistoryRejectsMissingPatientAndDuplicateEntry()
    {
        var h = new ClinicalTestHarness();
        var missing = await RecordHistoryAsync(h, Guid.NewGuid(), ClinicalHistoryStatus.NotAsked, "", null, null);
        Assert.Equal("patient_not_found", missing.Outcome);
        var req = MakeHistoryRequest(h.PatientId, ClinicalHistoryStatus.NoneReported, "");
        Assert.Equal("accepted", (await h.Sut.RecordMedicalHistoryAsync(h.DentistId, req, CancellationToken.None)).Outcome);
        Assert.Equal("duplicate_entry", (await h.Sut.RecordMedicalHistoryAsync(h.DentistId, req, CancellationToken.None)).Outcome);
    }

    [Fact]
    public async Task MedicalHistoryRejectsCrossPatientReconcileAndBlankPresentSummary()
    {
        var h = new ClinicalTestHarness();
        var other = await RecordHistoryAsync(h, h.OtherPatientId, ClinicalHistoryStatus.NoneReported, "", null, null);
        var cross = await RecordHistoryAsync(h, h.PatientId, ClinicalHistoryStatus.NoneReported, "", null, other.Data!.EntryId);
        Assert.Equal("validation_failed", cross.Outcome);
        var blank = await RecordHistoryAsync(h, h.PatientId, ClinicalHistoryStatus.Present, "  ", null, null);
        Assert.Equal("validation_failed", blank.Outcome);
    }

    [Theory]
    [InlineData(11, false)]
    [InlineData(48, false)]
    [InlineData(51, true)]
    [InlineData(85, true)]
    public async Task DentalChartAcceptsValidAdultAndPrimaryFdiTeeth(int tooth, bool expectedPrimary)
    {
        var h = new ClinicalTestHarness();
        var res = await h.Sut.RecordDentalChartEntryAsync(h.DentistId, MakeChartRequest(h.PatientId, tooth, "O"), CancellationToken.None);
        Assert.Equal("accepted", res.Outcome);
        Assert.Equal(expectedPrimary, res.Data!.IsPrimaryTooth);
        Assert.Single(await h.Sut.ListDentalChartAsync(h.DentistId, h.PatientId, CancellationToken.None));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(19)]
    [InlineData(49)]
    [InlineData(50)]
    [InlineData(56)]
    [InlineData(86)]
    [InlineData(91)]
    public async Task DentalChartRejectsInvalidFdiToothNumbers(int invalidTooth)
    {
        var h = new ClinicalTestHarness();
        var res = await h.Sut.RecordDentalChartEntryAsync(h.DentistId, MakeChartRequest(h.PatientId, invalidTooth, "M"), CancellationToken.None);
        Assert.Equal("validation_failed", res.Outcome);
        Assert.Equal("invalid_fdi_tooth", res.Detail);
    }

    [Fact]
    public async Task DentalChartCorrectionRequiresReasonAndSamePatientTarget()
    {
        var h = new ClinicalTestHarness();
        var orig = await h.Sut.RecordDentalChartEntryAsync(h.DentistId, MakeChartRequest(h.PatientId, 26, "Full"), CancellationToken.None);
        var noReason = await h.Sut.RecordDentalChartEntryAsync(h.DentistId, MakeChartRequest(h.PatientId, 26, "Full", orig.Data!.EntryId, " "), CancellationToken.None);
        Assert.Equal("validation_failed", noReason.Outcome);
        var cross = await h.Sut.RecordDentalChartEntryAsync(h.DentistId, MakeChartRequest(h.OtherPatientId, 26, "Full", orig.Data.EntryId, "Wrong"), CancellationToken.None);
        Assert.Equal("validation_failed", cross.Outcome);
        var valid = await h.Sut.RecordDentalChartEntryAsync(h.DentistId, MakeChartRequest(h.PatientId, 26, "Full", orig.Data.EntryId, "Fix"), CancellationToken.None);
        Assert.Equal("accepted", valid.Outcome);
    }

    [Fact]
    public async Task VisitDraftUpdatesWithOptimisticConcurrency()
    {
        var h = new ClinicalTestHarness();
        var created = await CreateDraftVisitAsync(h, h.PatientId);
        Assert.Equal(ClinicalVisitStatus.Draft, created.Data!.Status);
        var stale = await h.Sut.UpdateVisitDraftAsync(h.DentistId, created.Data.VisitId, new(99, "D", "T", "N"), CancellationToken.None);
        Assert.Equal("conflict", stale.Outcome);
        var updated = await h.Sut.UpdateVisitDraftAsync(h.DentistId, created.Data.VisitId, new(1, "Caries", "Filling", "Composite"), CancellationToken.None);
        Assert.Equal("accepted", updated.Outcome);
        Assert.Equal(2, updated.Data!.RowVersion);
    }

    [Fact]
    public async Task FinalizedVisitRejectsSubsequentEdits()
    {
        var h = new ClinicalTestHarness();
        var created = await CreateDraftVisitAsync(h, h.PatientId);
        var finalized = await h.Sut.FinalizeVisitAsync(h.DentistId, created.Data!.VisitId, new(1), CancellationToken.None);
        Assert.Equal(ClinicalVisitStatus.Finalized, finalized.Data!.Status);
        Assert.Equal(ClinicalTestHarness.FixedNow, finalized.Data.FinalizedUtc);
        var afterEdit = await h.Sut.UpdateVisitDraftAsync(h.DentistId, created.Data.VisitId, new(2, "X", "Y", "Z"), CancellationToken.None);
        Assert.Equal("visit_already_finalized", afterEdit.Outcome);
    }

    [Fact]
    public async Task VisitAmendmentRequiresFinalizedVisitAndNonEmptyReason()
    {
        var h = new ClinicalTestHarness();
        var draft = await CreateDraftVisitAsync(h, h.PatientId);
        var onDraft = await h.Sut.AppendVisitAmendmentAsync(h.DentistId, draft.Data!.VisitId, new(Guid.NewGuid(), "Reason", "D", "T", "N"), CancellationToken.None);
        Assert.Equal("visit_not_finalized", onDraft.Outcome);
        await h.Sut.FinalizeVisitAsync(h.DentistId, draft.Data.VisitId, new(1), CancellationToken.None);
        var noReason = await h.Sut.AppendVisitAmendmentAsync(h.DentistId, draft.Data.VisitId, new(Guid.NewGuid(), " ", "D", "T", "N"), CancellationToken.None);
        Assert.Equal("validation_failed", noReason.Outcome);
    }

    [Fact]
    public async Task VisitAmendmentAppendsImmutableFinalizedLineageRecord()
    {
        var h = new ClinicalTestHarness();
        var draft = await CreateDraftVisitAsync(h, h.PatientId);
        await h.Sut.FinalizeVisitAsync(h.DentistId, draft.Data!.VisitId, new(1), CancellationToken.None);
        var amended = await h.Sut.AppendVisitAmendmentAsync(h.DentistId, draft.Data.VisitId, new(Guid.NewGuid(), "Add pulp test", "D2", "T2", "N2"), CancellationToken.None);
        Assert.Equal("accepted", amended.Outcome);
        Assert.Equal(draft.Data.VisitId, amended.Data!.AmendsVisitId);
        Assert.Equal(ClinicalVisitStatus.Finalized, amended.Data.Status);
        Assert.Equal(2, (await h.Sut.ListVisitsAsync(h.DentistId, h.PatientId, CancellationToken.None)).Count);
    }

    [Fact]
    public async Task TreatmentPlanOrdersStepsAndComputesTotalsAndStepStatus()
    {
        var h = new ClinicalTestHarness();
        var (s1, s2) = (Guid.NewGuid(), Guid.NewGuid());
        var created = await CreateTwoStepPlanAsync(h, s1, s2);
        Assert.Equal(18500.50m, created.Data!.EstimatedTotalNpr);
        Assert.Equal(s1, created.Data.Steps[0].StepId);
        var done = await h.Sut.UpdateTreatmentPlanStepAsync(h.DentistId, created.Data.PlanId, s1, new(TreatmentPlanStepStatus.Completed, "Done"), CancellationToken.None);
        Assert.Equal(1, done.Data!.CompletedSteps);
        var cancelled = await h.Sut.UpdateTreatmentPlanStepAsync(h.DentistId, created.Data.PlanId, s2, new(TreatmentPlanStepStatus.Cancelled, "Deferred"), CancellationToken.None);
        Assert.Equal(6500.00m, cancelled.Data!.EstimatedTotalNpr);
    }

    [Fact]
    public async Task TreatmentPlanRejectsInvalidStepsAndConcurrencyConflict()
    {
        var h = new ClinicalTestHarness();
        var bad = new CreateTreatmentPlanRequest(Guid.NewGuid(), h.PatientId, "Bad", [new(Guid.NewGuid(), 1, null, 99, "Bad", 100m)]);
        Assert.Equal("validation_failed", (await h.Sut.CreateTreatmentPlanAsync(h.DentistId, bad, CancellationToken.None)).Outcome);
        var (s1, s2) = (Guid.NewGuid(), Guid.NewGuid());
        var plan = await CreateTwoStepPlanAsync(h, s1, s2);
        h.Repo.ForcePlanUpdateConflict = true;
        var conflict = await h.Sut.UpdateTreatmentPlanStepAsync(h.DentistId, plan.Data!.PlanId, s1, new(TreatmentPlanStepStatus.InProgress), CancellationToken.None);
        Assert.Equal("conflict", conflict.Outcome);
    }

    [Fact]
    public async Task ImageRegistrationChecksIntegrityAndPreservesImageOnLinkCorrection()
    {
        var h = new ClinicalTestHarness();
        var v1 = await CreateDraftVisitAsync(h, h.PatientId);
        var v2 = await CreateDraftVisitAsync(h, h.PatientId);
        h.Storage.NextIntegrityResult = false;
        Assert.Equal("integrity_check_failed", (await h.Sut.RegisterImageAsync(h.DentistId, MakeImageRequest(h.PatientId, v1.Data!.VisitId), CancellationToken.None)).Outcome);
        h.Storage.NextIntegrityResult = true;
        var ok = await h.Sut.RegisterImageAsync(h.DentistId, MakeImageRequest(h.PatientId, v1.Data.VisitId), CancellationToken.None);
        var linked = await h.Sut.CorrectImageLinkAsync(h.DentistId, ok.Data!.ImageId, new(v2.Data!.VisitId, "Re-linked visit"), CancellationToken.None);
        Assert.Equal(v2.Data.VisitId, linked.Data!.VisitId);
        Assert.Equal(ok.Data.SyntheticStorageKey, linked.Data.SyntheticStorageKey);
    }

    [Fact]
    public async Task ImageRejectsInvalidMetadataAndCrossPatientVisitLink()
    {
        var h = new ClinicalTestHarness();
        var otherVisit = await CreateDraftVisitAsync(h, h.OtherPatientId);
        var badMime = MakeImageRequest(h.PatientId, null) with { ContentType = "application/pdf" };
        Assert.Equal("validation_failed", (await h.Sut.RegisterImageAsync(h.DentistId, badMime, CancellationToken.None)).Outcome);
        var tooBig = MakeImageRequest(h.PatientId, null) with { ByteLength = 25_000_001 };
        Assert.Equal("validation_failed", (await h.Sut.RegisterImageAsync(h.DentistId, tooBig, CancellationToken.None)).Outcome);
        var badSha = MakeImageRequest(h.PatientId, null) with { Sha256Hex = "not-a-sha" };
        Assert.Equal("validation_failed", (await h.Sut.RegisterImageAsync(h.DentistId, badSha, CancellationToken.None)).Outcome);
        Assert.Equal("validation_failed", (await h.Sut.RegisterImageAsync(h.DentistId, MakeImageRequest(h.PatientId, otherVisit.Data!.VisitId), CancellationToken.None)).Outcome);
    }

    private static Task<ClinicalMutationResult<MedicalHistoryEntryDto>> RecordHistoryAsync(
        ClinicalTestHarness h, Guid patientId, string status, string summary, string? unknownReason, Guid? reconciles) =>
        h.Sut.RecordMedicalHistoryAsync(h.DentistId, MakeHistoryRequest(patientId, status, summary, unknownReason, reconciles), CancellationToken.None);

    private static RecordMedicalHistoryRequest MakeHistoryRequest(
        Guid patientId, string status, string summary, string? unknownReason = null, Guid? reconciles = null) =>
        new(Guid.NewGuid(), patientId, ClinicalHistoryCategory.Allergies, status, summary, "intake", null, unknownReason, reconciles);

    private static RecordDentalChartEntryRequest MakeChartRequest(
        Guid patientId, int tooth, string surface, Guid? corrects = null, string? reason = null) =>
        new(Guid.NewGuid(), patientId, tooth, surface, ChartFindingKind.Observed, "Caries", "Synthetic note", corrects, reason);

    private static Task<ClinicalMutationResult<ClinicalVisitDto>> CreateDraftVisitAsync(ClinicalTestHarness h, Guid patientId) =>
        h.Sut.CreateVisitAsync(h.DentistId,
            new(Guid.NewGuid(), patientId, null, "Initial", "Exam", "Notes", "Paper-12", new DateOnly(2026, 12, 1)),
            CancellationToken.None);

    private static Task<ClinicalMutationResult<TreatmentPlanDto>> CreateTwoStepPlanAsync(ClinicalTestHarness h, Guid s1, Guid s2) =>
        h.Sut.CreateTreatmentPlanAsync(h.DentistId,
            new(Guid.NewGuid(), h.PatientId, "Endo Plan",
                [new(s2, 2, null, 36, "Crown", 12000.50m), new(s1, 1, null, 36, "RCT", 6500.00m)]),
            CancellationToken.None);

    private static RegisterClinicalImageRequest MakeImageRequest(Guid patientId, Guid? visitId) =>
        new(Guid.NewGuid(), patientId, visitId, "periapical_xray", "image/png", 102400, ClinicalTestHarness.ValidSha, false, "synth/img-01.png");
}
