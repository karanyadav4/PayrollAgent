namespace PayrollAgent.Domain.Entities;

public class Business
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string LegalName { get; set; }
    public Constitution Constitution { get; set; }
    public required string Pan { get; set; }
    public string? Tan { get; set; }
    public string? Gstin { get; set; }
    public required string AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public required string City { get; set; }
    public required string State { get; set; }
    public required string Pincode { get; set; }
    public required string Email { get; set; }
    public required string Phone { get; set; }
    public string? PfEstablishmentCode { get; set; }
    public string? EsiEmployerCode { get; set; }
    public string? PtRegistrationNumber { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<Employee> Employees { get; set; } = [];
}
