using System;
using System.Linq;

namespace Janaki.Proofs.SyntheticComponents.Components.Clinic;

public static class ClinicChecks
{
    public static int Run()
        => SearchChecks() + ScopeChecks() + ValidationChecks() + PreviewChecks() + ConfirmChecks();

    private static ISyntheticPatientService Fresh()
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

    private static void Expect(bool condition, string description, ref int count)
    {
        if (!condition)
            throw new InvalidOperationException($"Clinic synthetic check failed: {description}");
        count++;
    }
}
