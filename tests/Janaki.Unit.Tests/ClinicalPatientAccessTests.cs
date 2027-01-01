using Janaki.Contracts;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class ClinicalPatientAccessTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task UnassignedDentistCannotReadAnyClinicalList()
    {
        var h = new ClinicalTestHarness();
        await AssertRefusedAsync(() => h.Sut.ListMedicalHistoryAsync(h.UnassignedDentistId, h.PatientId, None));
        await AssertRefusedAsync(() => h.Sut.ListDentalChartAsync(h.UnassignedDentistId, h.PatientId, None));
        await AssertRefusedAsync(() => h.Sut.ListVisitsAsync(h.UnassignedDentistId, h.PatientId, None));
        await AssertRefusedAsync(() => h.Sut.ListTreatmentPlansAsync(h.UnassignedDentistId, h.PatientId, None));
        await AssertRefusedAsync(() => h.Sut.ListImagesAsync(h.UnassignedDentistId, h.PatientId, None));
        Assert.DoesNotContain(h.Audit.Entries, e => e.Outcome == "allowed");
    }

    [Fact]
    public async Task UnassignedDentistCannotUpdateFinalizeOrAmendVisit()
    {
        var h = new ClinicalTestHarness();
        var id = Guid.NewGuid();
        await h.Sut.CreateVisitAsync(h.DentistId, new(id, h.PatientId, null, "Own", "Own", "Own"), None);
        await AssertRefusedAsync(() => h.Sut.UpdateVisitDraftAsync(h.UnassignedDentistId, id, new(1, "X", "X", "X"), None));
        await AssertRefusedAsync(() => h.Sut.FinalizeVisitAsync(h.UnassignedDentistId, id, new(1), None));
        Assert.Equal("accepted", (await h.Sut.FinalizeVisitAsync(h.DentistId, id, new(1), None)).Outcome);
        await AssertRefusedAsync(() => h.Sut.AppendVisitAmendmentAsync(h.UnassignedDentistId, id, new(Guid.NewGuid(), "Why", "X", "X", "X"), None));
        Assert.Equal("Own", Assert.Single(h.Repo.Visits.Values).Diagnosis);
    }

    [Fact]
    public async Task UnassignedDentistCannotChangePlanStep()
    {
        var h = new ClinicalTestHarness();
        var (plan, step) = (Guid.NewGuid(), Guid.NewGuid());
        var request = new CreateTreatmentPlanRequest(plan, h.PatientId, "Plan", [new(step, 1, null, 11, "Filling", 1000m)]);
        Assert.Equal("accepted", (await h.Sut.CreateTreatmentPlanAsync(h.DentistId, request, None)).Outcome);
        await AssertRefusedAsync(() => h.Sut.UpdateTreatmentPlanStepAsync(h.UnassignedDentistId, plan, step, new(TreatmentPlanStepStatus.Completed), None));
        Assert.Equal(TreatmentPlanStepStatus.Planned, h.Repo.Plans[plan].Steps[0].Status);
    }

    [Fact]
    public async Task UnassignedDentistCannotRelinkImage()
    {
        var h = new ClinicalTestHarness();
        var id = Guid.NewGuid();
        var image = new ClinicalImageMetadataRecord(
            id, h.PatientId, null, "xray", "image/png", 10, ClinicalTestHarness.ValidSha, false, "synthetic/a.png", null, h.DentistId, ClinicalTestHarness.FixedNow);
        await h.Repo.TryInsertImageAsync(image, None);
        await AssertRefusedAsync(() => h.Sut.CorrectImageLinkAsync(h.UnassignedDentistId, id, new(null, "Wrong visit"), None));
    }

    private static async Task AssertRefusedAsync(Func<Task> action)
    {
        var error = await Assert.ThrowsAsync<UnauthorizedAccessException>(action);
        Assert.Equal("patient_access_denied", error.Message);
    }
}
