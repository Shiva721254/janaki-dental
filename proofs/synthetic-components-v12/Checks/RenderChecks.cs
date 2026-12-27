using Janaki.Proofs.SyntheticComponents.Appointments;
using Janaki.Proofs.SyntheticComponents.Components.Clinic;
using Janaki.Proofs.SyntheticComponents.Components.Mobile;
using Janaki.Proofs.SyntheticComponents.Components.Clinical;
using Janaki.Proofs.SyntheticComponents.Components.Billing;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

internal static class RenderChecks
{
    public static async Task<int> RunAsync()
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        return await RenderExisting(renderer) + await RenderNew(renderer) + await RenderAdministration(renderer);
    }

    private static async Task<int> RenderExisting(HtmlRenderer renderer)
    {
        var clinic = await RenderClinic(renderer);
        var mobile = await Render<MobileWorkspacePanel>(renderer, ParameterView.Empty);
        var appointments = await Render<AppointmentPanel>(renderer, ParameterView.Empty);
        Require(clinic, "Patient registry", "Fictional data only");
        Require(mobile, "Synthetic review only", "Schedule");
        Require(appointments, "Synthetic appointment lab", "LAB-01");
        return 6;
    }

    private static async Task<int> RenderNew(HtmlRenderer renderer)
    {
        var clinical = await Render<ClinicalWorkspacePanel>(renderer, ParameterView.Empty);
        var billing = await Render<BillingWorkspacePanel>(renderer, ParameterView.Empty);
        Require(clinical, "Clinical workspace demonstrator", "Clinical gates P04 and E06 remain held.");
        Require(billing, "Synthetic billing workspace", "Fictional draft only");
        return 4;
    }

    private static async Task<int> RenderAdministration(HtmlRenderer renderer)
    {
        var agenda = new AppointmentService(new InMemoryAppointmentRepository());
        var billing = new AppointmentBillingPreparationService(agenda, new BillingFixtureCatalogue(), new InMemoryAppointmentBillingRepository());
        var reader = new AdministrativeDailyReader(new AppointmentDayUtilizationReader(agenda), billing);
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?> { ["Reader"] = reader });
        var html = await Render<AdministrativeDailyPanel>(renderer, parameters);
        Require(html, "Fictional daily operations", "Not a clinical record");
        if (html.Contains("JD-", StringComparison.Ordinal) || html.Contains("LAB-", StringComparison.Ordinal)) throw new InvalidOperationException("Admin aggregate must not expose patient IDs");
        return 3;
    }

    private static Task<string> RenderClinic(HtmlRenderer renderer)
    {
        var service = new SyntheticPatientService(new InMemorySyntheticPatientRepository());
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?> { ["PatientService"] = service });
        return Render<ClinicPatientPanel>(renderer, parameters);
    }

    private static Task<string> Render<T>(HtmlRenderer renderer, ParameterView parameters) where T : IComponent =>
        renderer.Dispatcher.InvokeAsync(async () =>
        {
            var root = await renderer.RenderComponentAsync<T>(parameters);
            return root.ToHtmlString();
        });

    private static void Require(string html, string heading, string fixture)
    {
        if (!html.Contains(heading, StringComparison.Ordinal) || !html.Contains(fixture, StringComparison.Ordinal))
            throw new InvalidOperationException($"Missing expected synthetic render markers: {heading}, {fixture}");
    }
}

