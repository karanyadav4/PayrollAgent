using PayrollAgent.Domain.Payroll;

namespace PayrollAgent.Domain.Entities;

/// <summary>One salary revision. Monthly amounts in rupees. History is kept so past months use the salary in force then.</summary>
public class SalaryStructure
{
    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public DateOnly EffectiveFrom { get; set; }

    public decimal Basic { get; set; }
    public decimal DearnessAllowance { get; set; }
    public decimal Hra { get; set; }
    public decimal Conveyance { get; set; }
    public decimal SpecialAllowance { get; set; }
    public decimal OtherAllowance { get; set; }

    /// <summary>When true, PF is calculated on wages capped at the statutory ceiling.</summary>
    public bool RestrictPfToCeiling { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public SalaryComponents Components =>
        new(Basic, DearnessAllowance, Hra, Conveyance, SpecialAllowance, OtherAllowance);
}
