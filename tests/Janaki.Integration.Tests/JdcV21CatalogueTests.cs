using System.Reflection;
using System.Text.RegularExpressions;
using Janaki.Clinic.UI.Components;
using Janaki.Contracts;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Janaki.Integration.Tests;

public sealed class JdcV21CatalogueTests
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public async Task DefaultCatalogueShowsThreeFictionalTreatmentsWithExactFeesAndDurations()
    {
        var html = await RenderCatalogue();
        Assert.Contains("3 of 3 treatments shown.", html, StringComparison.Ordinal);
        Assert.Equal(3, Regex.Count(html, "class=\"catalogue-treatment\""));
        AssertTreatment(html, "Demo examination", "30 minutes", "NPR 650.25", "Active");
        AssertTreatment(html, "Demo cleaning", "45 minutes", "NPR 1,250.50", "Active");
        AssertTreatment(html, "Demo archived treatment", "20 minutes", "NPR 900.00", "Inactive");
    }

    [Fact]
    public void ActiveFilterDoesNotMutateSourceAndCanBeReset()
    {
        var catalogue = new JdcV21TreatmentCatalogue();
        var original = Visible(catalogue);
        SetActiveOnly(catalogue, true);
        Assert.Equal(2, Visible(catalogue).Length);
        Assert.All(Visible(catalogue), treatment => Assert.True(treatment.IsActive));
        SetActiveOnly(catalogue, false);
        Assert.Equal(original, Visible(catalogue));
        Assert.Single(Visible(catalogue), treatment => !treatment.IsActive);
    }

    [Fact]
    public async Task ActiveFilterIsLabeledOptIn()
    {
        var html = await RenderCatalogue();
        var checkbox = Regex.Match(html, "<input\\b[^>]*id=\"jdc-v21-catalogue-active-only\"[^>]*>").Value;
        Assert.NotEmpty(checkbox);
        Assert.Contains("type=\"checkbox\"", checkbox, StringComparison.Ordinal);
        Assert.DoesNotContain("checked", checkbox, StringComparison.Ordinal);
        Assert.Contains("Show active treatments only", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadOnlyFixtureDisclosesNoPriceListBookingOrPaymentAndNoWriteControls()
    {
        var html = await RenderCatalogue();
        Assert.Contains("Fictional local fixture only.", html, StringComparison.Ordinal);
        Assert.Contains("not a clinic price list, booking or payment.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<form", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<button", html, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(html, "<input\\b").Cast<Match>());
    }

    [Fact]
    public async Task CatalogueDoesNotRenderOpaqueOrInternalTreatmentIdentifiers()
    {
        var html = await RenderCatalogue();
        foreach (var treatment in Visible(new JdcV21TreatmentCatalogue()))
        {
            Assert.DoesNotContain(treatment.TreatmentId.ToString(), html, StringComparison.Ordinal);
            Assert.DoesNotContain(treatment.Code, html, StringComparison.Ordinal);
        }
    }

    private static void AssertTreatment(string html, string name, string duration, string fee, string state)
    {
        var row = Regex.Matches(html, "<li\\b[^>]*class=\"catalogue-treatment\"[^>]*>.*?</li>", RegexOptions.Singleline)
            .Cast<Match>().Single(item => item.Value.Contains(name, StringComparison.Ordinal)).Value;
        Assert.Contains(duration, row, StringComparison.Ordinal);
        Assert.Contains(fee, row, StringComparison.Ordinal);
        Assert.Matches($"class=\"catalogue-state\"[^>]*>{Regex.Escape(state)}</p>", row);
    }

    private static TreatmentDetailDto[] Visible(JdcV21TreatmentCatalogue catalogue) =>
        (TreatmentDetailDto[])typeof(JdcV21TreatmentCatalogue).GetMethod("VisibleTreatments", PrivateInstance)!.Invoke(catalogue, null)!;

    private static void SetActiveOnly(JdcV21TreatmentCatalogue catalogue, bool enabled) =>
        typeof(JdcV21TreatmentCatalogue).GetField("activeOnly", PrivateInstance)!.SetValue(catalogue, enabled);

    private static async Task<string> RenderCatalogue()
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var result = await renderer.RenderComponentAsync<JdcV21TreatmentCatalogue>();
            return result.ToHtmlString();
        });
    }
}
