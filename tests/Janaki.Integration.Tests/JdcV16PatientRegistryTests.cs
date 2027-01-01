using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV16PatientRegistryTests
{
    private static readonly Guid PatientId = Guid.Parse("00000000-0000-0000-0000-000000000101");
    private const string PrivatePhone = "SYNTHETIC-PRIVATE-PHONE";
    private const string PrivateNote = "SYNTHETIC-PRIVATE-NOTE";

    [Fact]
    public async Task ScopedPatientHasNamedKeyboardOperableSummaryControlWithoutPrivateData()
    {
        var html = await RenderAsync([Patient()]);
        Assert.Contains("type=\"button\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Patient summary for Scoped Alpha\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-pressed=\"false\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-controls=\"jdc-v16-patient-summary\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Selected patient", html, StringComparison.Ordinal);
        AssertNoSensitiveFields(html);
    }

    [Fact]
    public async Task EmptyPatientScopeHasNoSummaryControlsOrSelectedPatient()
    {
        var html = await RenderAsync([]);
        Assert.Contains("No patient records available.", html, StringComparison.Ordinal);
        Assert.Contains("id=\"jdc-v16-patient-summary\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-live=\"polite\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("patient-summary-toggle", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Selected patient", html, StringComparison.Ordinal);
        AssertNoSensitiveFields(html);
    }

    private static void AssertNoSensitiveFields(string html)
    {
        Assert.DoesNotContain(PatientId.ToString(), html, StringComparison.Ordinal);
        Assert.DoesNotContain(PrivatePhone, html, StringComparison.Ordinal);
        Assert.DoesNotContain(PrivateNote, html, StringComparison.Ordinal);
        Assert.DoesNotContain("1990-01-02", html, StringComparison.Ordinal);
    }

    private static PatientDetailsDto Patient() => new(PatientId, "DEMO-101", "Scoped Alpha", PrivatePhone,
        new DateOnly(1990, 1, 2), PrivateNote, true, 1, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);

    private static async Task<string> RenderAsync(PatientDetailsDto[] patients)
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var parameters = ParameterView.FromDictionary(new Dictionary<string, object?> { ["Patients"] = patients });
            var result = await renderer.RenderComponentAsync<JdcV14PatientRegistry>(parameters);
            return result.ToHtmlString();
        });
    }
}
