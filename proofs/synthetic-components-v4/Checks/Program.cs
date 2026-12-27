using Janaki.Proofs.SyntheticComponents.Appointments;
using Janaki.Proofs.SyntheticComponents.Components.Clinic;
using Janaki.Proofs.SyntheticComponents.Components.Mobile;
using Janaki.Proofs.SyntheticComponents.Components.Clinical;
using Janaki.Proofs.SyntheticComponents.Components.Billing;

var clinic = ClinicChecks.Run();
var mobile = MobileChecks.Run();
var appointments = AppointmentChecks.Run();
var clinical = ClinicalChecks.Run();
var billing = BillingChecks.Run();
var rendered = await RenderChecks.RunAsync();
Console.WriteLine($"Clinic: {clinic} assertions passed");
Console.WriteLine($"Mobile: {mobile} assertions passed");
Console.WriteLine($"Appointments: {appointments} assertions passed");
Console.WriteLine($"Clinical concept: {clinical} assertions passed");
Console.WriteLine($"Billing concept: {billing} assertions passed");
Console.WriteLine($"Static render: {rendered} assertions passed");
Console.WriteLine($"Total: {clinic + mobile + appointments + clinical + billing + rendered} assertions passed");