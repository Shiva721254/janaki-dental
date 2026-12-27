using Janaki.Proofs.SyntheticComponents.Appointments;
using Janaki.Proofs.SyntheticComponents.Components.Clinic;
using Janaki.Proofs.SyntheticComponents.Components.Mobile;

var clinic = ClinicChecks.Run();
var mobile = MobileChecks.Run();
var appointments = AppointmentChecks.Run();
Console.WriteLine($"Clinic: {clinic} assertions passed");
Console.WriteLine($"Mobile: {mobile} assertions passed");
Console.WriteLine($"Appointments: {appointments} assertions passed");
var rendered = await RenderChecks.RunAsync();
Console.WriteLine($"Static render: {rendered} assertions passed");
Console.WriteLine($"Total: {clinic + mobile + appointments + rendered} assertions passed");