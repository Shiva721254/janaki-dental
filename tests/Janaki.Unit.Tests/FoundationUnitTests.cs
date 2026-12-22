using Janaki.Clinic.Api.Application;
using Janaki.Contracts;
using Janaki.Infrastructure.Time;
using Janaki.Modules.Access;
using Janaki.Modules.Appointments;
using Janaki.Modules.Billing;
using Janaki.Modules.Catalogue;
using Janaki.Modules.Clinical;
using Janaki.Modules.Patients;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class FoundationUnitTests
{
    [Fact]
    public void SystemClinicClockConvertsUtcToKathmanduPlusFiveFortyFive()
    {
        var clock = new SystemClinicClock();
        var utc = new DateTimeOffset(2027, 1, 10, 4, 15, 0, TimeSpan.Zero);
        var clinicTime = clock.ToClinicTime(utc);
        Assert.Equal("Asia/Kathmandu", clock.ClinicTimeZoneId);
        Assert.Equal(TimeSpan.FromMinutes(345), clinicTime.Offset);
        Assert.Equal(10, clinicTime.Hour);
    }

    [Fact]
    public async Task PlatformStatusServiceReportsAllSixRegisteredModules()
    {
        var services = BuildFoundationServices();
        using var scope = services.BuildServiceProvider().CreateScope();
        var statusService = scope.ServiceProvider.GetRequiredService<IPlatformStatusService>();
        var status = await statusService.GetStatusAsync(CancellationToken.None);
        Assert.Equal(6, status.Modules.Count);
        Assert.All(status.Modules, m => Assert.True(m.IsRegistered));
    }

    private static ServiceCollection BuildFoundationServices()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IClinicClock, SystemClinicClock>();
        services.AddScoped<IPlatformStatusService, PlatformStatusService>();
        services.AddPatientsModule().AddAppointmentsModule().AddClinicalModule();
        services.AddBillingModule().AddCatalogueModule().AddAccessModule();
        return services;
    }
}
