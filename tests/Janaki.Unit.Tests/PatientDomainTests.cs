using Janaki.Contracts;
using Janaki.Modules.Patients.Domain;
using Xunit;

namespace Janaki.Unit.Tests;

public sealed class PatientDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 23);

    [Theory]
    [InlineData("  Sita   Sharma ", "Sita Sharma")]
    [InlineData("  जनक पाण्डे ", "जनक पाण्डे")]
    public void NormalizesNameWithoutDiscardingNepaliCharacters(string input, string expected) =>
        Assert.Equal(expected, PatientRules.NormalizeName(input));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Patient\nInjected")]
    public void RefusesInvalidName(string? name) =>
        Assert.Equal("invalid_patient_name", Assert.Throws<ArgumentException>(() => PatientRules.NormalizeName(name)).Message);

    [Theory]
    [InlineData("+977 (980) 123-4567", "+9779801234567")]
    [InlineData("980-1234567", "9801234567")]
    [InlineData(null, null)]
    public void NormalizesTelephoneFormatting(string? input, string? expected) =>
        Assert.Equal(expected, PatientRules.NormalizePhone(input));

    [Theory]
    [InlineData("12345")]
    [InlineData("call1234567")]
    [InlineData("++9771234567")]
    public void RejectsMalformedPhone(string input) =>
        Assert.Equal("invalid_patient_phone", Assert.Throws<ArgumentException>(() => PatientRules.NormalizePhone(input)).Message);

    [Fact]
    public void RejectsFutureBirthDate()
    {
        var input = SampleDemographics() with { DateOfBirth = Today.AddDays(1) };
        Assert.Equal("invalid_date_of_birth", Assert.Throws<ArgumentException>(() => PatientRules.Normalize(input, Today)).Message);
    }

    [Fact]
    public void CreatesVersionOneWithNormalizedClinicNumber()
    {
        var patient = MakePatient();
        Assert.Equal(1, patient.Record.RowVersion);
        Assert.Equal("JDC-01", patient.Record.ClinicNumber);
        Assert.True(patient.Record.IsActive);
        Assert.Equal(Now, patient.Record.UpdatedUtc);
    }

    [Fact]
    public void UpdateKeepsIdentityAndIncrementsVersion()
    {
        var patient = MakePatient();
        var input = new UpdatePatientRequest(1, SampleDemographics() with { FullName = "Changed Name" });
        var result = patient.Update(input, Now.AddMinutes(1), Today);
        Assert.NotNull(result);
        Assert.Equal(2, result.Record.RowVersion);
        Assert.Equal(patient.Record.PatientId, result.Record.PatientId);
        Assert.Equal("Changed Name", result.Record.FullName);
    }

    [Fact]
    public void RejectsStaleVersionAndVersionOverflow()
    {
        var patient = MakePatient();
        Assert.Null(patient.Update(new UpdatePatientRequest(2, SampleDemographics()), Now, Today));
        var overflow = new PatientAggregate(patient.Record with { RowVersion = long.MaxValue });
        Assert.Null(overflow.Deactivate(long.MaxValue, Now));
    }

    [Fact]
    public void DeactivatesWithoutDeletingIdentity()
    {
        var patient = MakePatient();
        var inactive = patient.Deactivate(1, Now.AddMinutes(1));
        Assert.NotNull(inactive);
        Assert.False(inactive.Record.IsActive);
        Assert.Equal(patient.Record.PatientId, inactive.Record.PatientId);
        Assert.Null(inactive.Deactivate(2, Now.AddMinutes(2)));
    }

    [Theory]
    [InlineData(ClinicRole.Receptionist, 2)]
    [InlineData(ClinicRole.Administrator, 2)]
    [InlineData(ClinicRole.Dentist, 1)]
    [InlineData(ClinicRole.DentalAssistant, 0)]
    [InlineData(ClinicRole.Owner, 0)]
    public void AppliesApprovedConservativeRolePolicy(ClinicRole role, int expected)
    {
        var staff = new StaffAccountSummaryDto(Guid.NewGuid(), "synthetic", "Test", true, [role], []);
        Assert.Equal(expected, (int)PatientRegistryPolicy.Resolve(staff));
        Assert.Equal(PatientRegistryAccess.Denied, PatientRegistryPolicy.Resolve(staff with { IsActive = false }));
    }

    [Fact]
    public void MissingStaffIsDenied() =>
        Assert.Equal(PatientRegistryAccess.Denied, PatientRegistryPolicy.Resolve(null));

    [Fact]
    public void SearchRecognizesNormalizedPhone()
    {
        var search = PatientRules.NormalizeSearch("980-1234567");
        Assert.Equal("9801234567", search.NormalizedPhone);
        Assert.Null(PatientRules.NormalizeSearch("Sita Sharma").NormalizedPhone);
    }

    [Fact]
    public void PatientDtoAndPersistenceRecordRedactDemographics()
    {
        var patient = MakePatient();
        Assert.DoesNotContain(patient.Record.FullName, patient.Record.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(patient.Record.FullName, patient.ToDto().ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(patient.Record.Phone!, patient.ToDto().ToString(), StringComparison.Ordinal);
    }

    private static PatientAggregate MakePatient() =>
        PatientAggregate.Create(new CreatePatientRequest(Guid.NewGuid(), " jdc-01 ", SampleDemographics()), Now, Today);

    private static PatientDemographicsInput SampleDemographics() =>
        new("Synthetic Patient", "9801234567", new DateOnly(2000, 1, 1), "Synthetic contact note");
}
