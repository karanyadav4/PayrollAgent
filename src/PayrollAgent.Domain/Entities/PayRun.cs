using PayrollAgent.Domain.Payroll;

namespace PayrollAgent.Domain.Entities;

/// <summary>
/// One month's payroll for a business. A draft keeps only the unpaid-leave days, and its payslips are worked
/// out when it is read. Approving saves the payslips. Locking marks them as paid, for good.
/// </summary>
public class PayRun
{
    public Guid Id { get; set; }
    public Guid BusinessId { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public PayRunStatus Status { get; set; }

    /// <summary>Loss-of-pay days by employee id. Employees who are not listed have none.</summary>
    public Dictionary<Guid, decimal> LopDays { get; set; } = [];

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ApprovedAt { get; set; }
    public string? ApprovedByUserId { get; set; }
    public DateTimeOffset? LockedAt { get; set; }
    public string? LockedByUserId { get; set; }

    public List<PayRunLine> Lines { get; set; } = [];
}

/// <summary>
/// One employee's payslip in a pay run. The code and name are copies, so the record of what was paid
/// does not change when the employee does.
/// </summary>
public class PayRunLine
{
    public Guid Id { get; set; }
    public Guid PayRunId { get; set; }
    public Guid EmployeeId { get; set; }
    public required string EmployeeCode { get; set; }
    public required string EmployeeName { get; set; }
    public decimal LopDays { get; set; }
    public required Payslip Payslip { get; set; }
}
