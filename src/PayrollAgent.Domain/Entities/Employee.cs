namespace PayrollAgent.Domain.Entities;

public class Employee
{
    public Guid Id { get; set; }
    public Guid BusinessId { get; set; }
    public Business? Business { get; set; }
    public required string EmployeeCode { get; set; }

    // Personal details
    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    public string FullName => $"{FirstName} {LastName}";
    public DateOnly DateOfBirth { get; set; }
    public Gender Gender { get; set; }
    public string? FatherOrSpouseName { get; set; }
    public string? Email { get; set; }
    public required string Phone { get; set; }
    public required string AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public required string City { get; set; }
    public required string State { get; set; }
    public required string Pincode { get; set; }
    public string? EmergencyContact { get; set; }

    // Job
    public required string Designation { get; set; }
    public string? Department { get; set; }
    public EmploymentType EmploymentType { get; set; } = EmploymentType.Permanent;
    public DateOnly DateOfJoining { get; set; }
    public DateOnly? DateOfExit { get; set; }
    /// <summary>State the employee works in; decides professional tax.</summary>
    public required string WorkState { get; set; }

    // Tax and statutory IDs
    public string? Pan { get; set; }
    /// <summary>Only the last 4 digits. The full Aadhaar number is deliberately not stored.</summary>
    public string? AadhaarLast4 { get; set; }
    public string? Uan { get; set; }
    public string? EsiIpNumber { get; set; }
    public TaxRegime TaxRegime { get; set; } = TaxRegime.New;
    /// <summary>Excluded from PF (joined above the wage ceiling and never a PF member).</summary>
    public bool PfOptedOut { get; set; }

    // Bank
    public string? BankAccountName { get; set; }
    public string? BankAccountNumber { get; set; }
    public string? BankIfsc { get; set; }
    public string? BankName { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<SalaryStructure> SalaryStructures { get; set; } = [];

    /// <summary>Active up to and including the exit date.</summary>
    public EmployeeStatus StatusOn(DateOnly date) =>
        DateOfExit is { } exit && exit < date ? EmployeeStatus.Exited : EmployeeStatus.Active;

    /// <summary>The salary structure in force on a date: the latest one effective on or before it.</summary>
    public SalaryStructure? SalaryOn(DateOnly date) =>
        SalaryStructures.Where(s => s.EffectiveFrom <= date).MaxBy(s => s.EffectiveFrom);

    /// <summary>The salary in force on the first date, and any that start after it up to the last date, oldest first.</summary>
    public List<SalaryStructure> SalariesDuring(DateOnly first, DateOnly last)
    {
        var current = SalaryOn(first);
        return SalaryStructures.Where(s => s == current || (s.EffectiveFrom > first && s.EffectiveFrom <= last))
            .OrderBy(s => s.EffectiveFrom).ToList();
    }

    /// <summary>The salary in force on a date or, before the first one starts, the first one.</summary>
    public SalaryStructure? SalaryOnOrFirst(DateOnly date) => SalaryOn(date) ?? SalaryStructures.MinBy(s => s.EffectiveFrom);

    /// <summary>True if they were employed for at least one day of the month.</summary>
    public bool EmployedDuring(int year, int month) => EmployedDaysIn(year, month) is not null;

    /// <summary>Their first and last day of employment within the month, or null if there is none.</summary>
    public (DateOnly First, DateOnly Last)? EmployedDaysIn(int year, int month)
    {
        var first = new DateOnly(year, month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        if (DateOfJoining > first) first = DateOfJoining;
        if (DateOfExit < last) last = DateOfExit.Value;
        return first <= last ? (first, last) : null;
    }
}
