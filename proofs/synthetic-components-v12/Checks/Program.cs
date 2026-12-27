using Janaki.Proofs.SyntheticComponents.Appointments;
using Janaki.Proofs.SyntheticComponents.Components.Clinic;
using Janaki.Proofs.SyntheticComponents.Components.Mobile;
using Janaki.Proofs.SyntheticComponents.Components.Clinical;
using Janaki.Proofs.SyntheticComponents.Components.Billing;

var clinic = ClinicChecks.Run() + ClinicV11Checks.Run() + ClinicV12Checks.Run();
var mobile = MobileChecks.Run();
var appointments = AppointmentChecks.Run() + AppointmentV11Checks.Run() + AppointmentV12Checks.Run();
var clinical = ClinicalChecks.Run();
var billing = BillingChecks.Run() + AdministrativeV12Checks.Run();
var rendered = await RenderChecks.RunAsync();
var integrated = IntegrationChecks.Run() + ConnectedWorkflowChecks.Run() + ConnectedV9Checks.Run() + ConnectedV10Checks.Run();
Console.WriteLine($"Clinic: {clinic} assertions passed");
Console.WriteLine($"Mobile: {mobile} assertions passed");
Console.WriteLine($"Appointments: {appointments} assertions passed");
Console.WriteLine($"Clinical concept: {clinical} assertions passed");
Console.WriteLine($"Billing concept: {billing} assertions passed");
Console.WriteLine($"Static render: {rendered} assertions passed");
Console.WriteLine($"Cross-workspace: {integrated} assertions passed");
Console.WriteLine($"Total: {clinic + mobile + appointments + clinical + billing + rendered + integrated} assertions passed");



