# Architecture and dependency rules
Normative source: [SS-STD-001](SS-STD-001-master.md).

## Reference structure
```text
Presentation/         Controllers, Views, ViewModels
Application/          Contracts, Services, UseCases, DTOs
Domain/               Entities, ValueObjects, Rules
Infrastructure/       Repositories, Persistence, Integrations
Tests/                Unit, Integration, Architecture, E2E
```

Runtime flow: Controller → IService → Service → IRepository → Repository → database. Compile-time dependencies: presentation → application → domain; infrastructure → application/domain. No domain → infrastructure reference. The entry point/composition root may reference infrastructure to register adapters.

- Controllers bind input, authorize at boundary, delegate and map responses. No business rules, SQL or database context.
- Application contracts expose use cases, not HTTP types. Services coordinate application rules, domain operations and transactions.
- The domain owns business invariants and is independent of request and persistence frameworks where feasible.
- Repository contracts are focused on required data operations; implementations own query/persistence mechanics. Never return an unrestricted ORM query object across the boundary.
- Constructor injection is preferred; in functional languages use explicit injected ports. Avoid service locator, global mutable state and hidden dependencies.
- For small web apps use folders/modules before splitting into multiple packages. For APIs use MVC controllers or equivalent established server presentation boundary; views may be a separate client.
- Document exceptions and choices (including microservices, event-driven designs and non-web architecture) in an ADR.

## Illustrative C# contracts and injection
```csharp
public interface IPatientService
{
    Task<PatientDto?> FindAsync(int id, CancellationToken ct);
}
public interface IPatientRepository
{
    Task<Patient?> FindAsync(int id, CancellationToken ct);
}
public sealed class PatientService(IPatientRepository repository) : IPatientService
{
    public async Task<PatientDto?> FindAsync(int id, CancellationToken ct)
    {
        var patient = await repository.FindAsync(id, ct);
        return patient is null ? null : new PatientDto(patient.Id);
    }
}
```
The composition root registers both contracts to implementations. Example is illustrative, not a standalone application.
