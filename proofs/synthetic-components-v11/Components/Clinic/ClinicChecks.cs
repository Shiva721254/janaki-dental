using System;
using System.Linq;

namespace Janaki.Proofs.SyntheticComponents.Components.Clinic;

public static class ClinicChecks
{
    public static int Run()
        => SearchChecks() + ScopeChecks() + ValidationChecks() + PreviewChecks() + ConfirmChecks()
            + ProfileChecks() + ProfileScopeChecks() + NewProfileChecks()
            + EncounterChecks() + EncounterDeniedChecks() + InactiveEncounterCheck()
            + TimelineChecks() + TimelineDeniedChecks() + TimelineInactiveCheck() + ClinicAppointmentChecks.Run() + ClinicVisitPlanChecks.Run() + ClinicFollowUpChecks.Run();

    private static SyntheticPatientService Fresh()
        => new SyntheticPatientService(new InMemorySyntheticPatientRepository());

    private static int SearchChecks()
    {
        var service = Fresh();
        const ClinicDemoRole role = ClinicDemoRole.Receptionist;
        var count = 0;
        Expect(service.Search(role, "").Count == 0, "Empty query", ref count);
        Expect(service.Search(role, " Demo   Patient ").Count == 4, "Normalized demo search", ref count);
        Expect(service.Search(role, "DEMO-1001").Single().ClinicNumber == "JD-1001", "Exact token", ref count);
        Expect(service.Search(role, "DEMO-100").Count == 0, "No partial token", ref count);
        Expect(!service.Search(role, "JD-1004").Single().Active, "Inactive fixture", ref count);
        return count;
    }

    private static int ScopeChecks()
    {
        var service = Fresh();
        var draft = new SyntheticRegistrationDraft("Demo Patient E", "DEMO-1005");
        var count = 0;
        Expect(service.Search(ClinicDemoRole.Dentist, "Demo Patient").Count == 2, "Assigned scope", ref count);
        Expect(service.Search(ClinicDemoRole.Dentist, "JD-1002").Count == 0, "Unassigned record", ref count);
        Expect(service.Search((ClinicDemoRole)999, "Demo Patient").Count == 0, "Unknown role", ref count);
        Expect(service.ReviewRegistration(ClinicDemoRole.Dentist, draft) == RegistrationIssue.RestrictedRole, "Review denied", ref count);
        Expect(service.ConfirmRegistration(ClinicDemoRole.Dentist, draft).Issue == RegistrationIssue.RestrictedRole, "Commit denied", ref count);
        return count;
    }

    private static int ValidationChecks()
    {
        var service = Fresh();
        const ClinicDemoRole role = ClinicDemoRole.Receptionist;
        var count = 0;
        Expect(service.ReviewRegistration(role, new("Invalid", "DEMO-1005")) == RegistrationIssue.InvalidName, "Invalid label", ref count);
        Expect(service.ReviewRegistration(role, new("Demo Patient E", "INVALID")) == RegistrationIssue.InvalidToken, "Invalid token", ref count);
        Expect(service.ReviewRegistration(role, new("Demo Patient A", "DEMO-1005")) == RegistrationIssue.DuplicateName, "Duplicate label", ref count);
        Expect(service.ReviewRegistration(role, new("Demo Patient E", "DEMO-1001")) == RegistrationIssue.DuplicateToken, "Duplicate token", ref count);
        return count;
    }

    private static int PreviewChecks()
    {
        var service = Fresh();
        const ClinicDemoRole role = ClinicDemoRole.Receptionist;
        var count = 0;
        var draft = new SyntheticRegistrationDraft("Demo Patient E", "DEMO-1005");
        Expect(service.ReviewRegistration(role, draft) == RegistrationIssue.None, "Review valid draft", ref count);
        Expect(service.Search(role, "DEMO-1005").Count == 0, "Review has no mutation", ref count);
        Expect(service.Search(role, "Demo Patient").Count == 4, "Unchanged patient count", ref count);
        return count;
    }

    private static int ConfirmChecks()
    {
        var service = Fresh();
        var draft = new SyntheticRegistrationDraft(" Demo Patient E ", " DEMO-1005 ");
        const ClinicDemoRole role = ClinicDemoRole.Receptionist;
        var count = 0;
        var outcome = service.ConfirmRegistration(role, draft);
        Expect(outcome.Succeeded && outcome.Patient?.ClinicNumber == "JD-1005", "Confirm creates fixture", ref count);
        Expect(service.ConfirmRegistration(role, draft).Issue == RegistrationIssue.DuplicateName, "Repeat denied", ref count);
        Expect(service.Search(role, "JD-1005").Single().Name == "Demo Patient E", "Normalized record", ref count);
        Expect(Fresh().Search(role, "JD-1005").Count == 0, "Isolated instances", ref count);
        return count;
    }

    private static int ProfileChecks()
    {
        var service = Fresh();
        const ClinicDemoRole role = ClinicDemoRole.Receptionist;
        var count = 0;
        Expect(service.GetProfile(role, " jd-1001 ") == new SyntheticPatientProfile("JD-1001", "Demo Patient A", true), "Exact ID returns profile", ref count);
        Expect(service.GetProfile(role, "JD-1004") is { Active: false }, "Inactive profile shown", ref count);
        Expect(service.GetProfile(role, "JD-100") is null, "Partial ID rejected", ref count);
        Expect(service.GetProfile(role, "DEMO-1001") is null, "Phone token not a profile key", ref count);
        Expect(service.GetProfile(role, "") is null, "Empty ID rejected", ref count);
        return count;
    }

    private static int ProfileScopeChecks()
    {
        var service = Fresh();
        var count = 0;
        Expect(service.GetProfile(ClinicDemoRole.Dentist, "JD-1001") is { Active: true }, "Assigned dentist profile allowed", ref count);
        Expect(service.GetProfile(ClinicDemoRole.Dentist, "JD-1002") is null, "Unassigned profile denied", ref count);
        Expect(service.GetProfile(ClinicDemoRole.Unknown, "JD-1001") is null, "Unknown profile role denied", ref count);
        Expect(service.GetProfile((ClinicDemoRole)999, "JD-1001") is null, "Invalid profile role denied", ref count);
        Expect(service.GetProfile(ClinicDemoRole.Receptionist, "JD-9999") is null, "Unknown record denied", ref count);
        return count;
    }

    private static int NewProfileChecks()
    {
        var service = Fresh();
        const ClinicDemoRole role = ClinicDemoRole.Receptionist;
        var count = 0;
        var registration = service.ConfirmRegistration(role, new("Demo Patient E", "DEMO-1005"));
        Expect(registration.Succeeded && service.GetProfile(role, "JD-1005") is { Name: "Demo Patient E", Active: true }, "New registration profile", ref count);
        Expect(service.GetProfile(ClinicDemoRole.Dentist, "JD-1005") is null, "New registration not assigned", ref count);
        Expect(service.PrepareEncounter(ClinicDemoRole.Dentist, "JD-1005") is null, "New registration preparation denied", ref count);
        return count;
    }

    private static int EncounterChecks()
    {
        var repository = new InMemorySyntheticPatientRepository();
        var service = new SyntheticPatientService(repository);
        var before = repository.Snapshot();
        var count = 0;
        var preview = service.PrepareEncounter(ClinicDemoRole.Dentist, "JD-1001");
        Expect(preview == new SyntheticEncounterPreparation("JD-1001", "Demo Patient A"), "Assigned active preparation", ref count);
        Expect(service.PrepareEncounter(ClinicDemoRole.Dentist, "JD-1003")?.ClinicNumber == "JD-1003", "Separate identity selected", ref count);
        Expect(before.SequenceEqual(repository.Snapshot()), "Preparations cannot mutate repository", ref count);
        return count;
    }

    private static int EncounterDeniedChecks()
    {
        var service = Fresh();
        var count = 0;
        Expect(service.PrepareEncounter(ClinicDemoRole.Receptionist, "JD-1001") is null, "Reception preparation denied", ref count);
        Expect(service.PrepareEncounter(ClinicDemoRole.Dentist, "JD-1002") is null, "Unassigned preparation denied", ref count);
        Expect(service.PrepareEncounter(ClinicDemoRole.Dentist, "JD-9999") is null, "Unknown patient denied", ref count);
        Expect(service.PrepareEncounter(ClinicDemoRole.Unknown, "JD-1001") is null, "Unknown role denied", ref count);
        Expect(service.PrepareEncounter(ClinicDemoRole.Dentist, "JD-100") is null, "Partial ID preparation denied", ref count);
        return count;
    }

    private static int InactiveEncounterCheck()
    {
        var service = new SyntheticPatientService(new AssignedInactiveFixture());
        var count = 0;
        Expect(service.GetProfile(ClinicDemoRole.Dentist, "JD-1004") is { Active: false }, "Assigned inactive profile allowed", ref count);
        Expect(service.PrepareEncounter(ClinicDemoRole.Dentist, "JD-1004") is null, "Assigned inactive preparation denied", ref count);
        return count;
    }


    private static int TimelineChecks()
    {
        var repository = new InMemorySyntheticPatientRepository();
        var service = new SyntheticPatientService(repository);
        var before = repository.Snapshot();
        var timeline = service.GetVisitTimeline(ClinicDemoRole.Dentist, " jd-1001 ");
        var count = 0;
        Expect(timeline.Count == 2 && timeline[0].Day > timeline[1].Day, "Ordered fixed visit markers", ref count);
        Expect(timeline[0].Label == "Demo arrival review", "Only review milestone text", ref count);
        Expect(service.GetVisitTimeline(ClinicDemoRole.Dentist, "JD-1003").Count == 1, "Separate patient fixture", ref count);
        Expect(before.SequenceEqual(repository.Snapshot()), "Timeline read has no mutation", ref count);
        return count;
    }

    private static int TimelineDeniedChecks()
    {
        var service = Fresh();
        var count = 0;
        Expect(service.GetVisitTimeline(ClinicDemoRole.Receptionist, "JD-1001").Count == 0, "Reception timeline denied", ref count);
        Expect(service.GetVisitTimeline(ClinicDemoRole.Dentist, "JD-1002").Count == 0, "Unassigned timeline denied", ref count);
        Expect(service.GetVisitTimeline(ClinicDemoRole.Dentist, "JD-100").Count == 0, "Partial ID timeline denied", ref count);
        Expect(service.GetVisitTimeline(ClinicDemoRole.Dentist, "DEMO-1001").Count == 0, "Phone token timeline denied", ref count);
        Expect(service.GetVisitTimeline((ClinicDemoRole)999, "JD-1001").Count == 0, "Invalid role timeline denied", ref count);
        return count;
    }

    private static int TimelineInactiveCheck()
    {
        var service = new SyntheticPatientService(new AssignedInactiveFixture());
        var count = 0;
        Expect(service.GetVisitTimeline(ClinicDemoRole.Dentist, "JD-1004").Count == 0, "Inactive timeline denied", ref count);
        return count;
    }
    private sealed class AssignedInactiveFixture : ISyntheticPatientRepository
    {
        public System.Collections.Generic.IReadOnlyList<SyntheticPatient> Snapshot()
            => [new("JD-1004", "Demo Patient D", "DEMO-1004", false, true)];

        public SyntheticPatient? TryAdd(SyntheticRegistrationDraft draft) => throw new NotSupportedException();
    }

    private static void Expect(bool condition, string description, ref int count)
    {
        if (!condition)
            throw new InvalidOperationException($"Clinic synthetic check failed: {description}");
        count++;
    }
}
