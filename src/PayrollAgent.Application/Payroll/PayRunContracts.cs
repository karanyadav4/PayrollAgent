using PayrollAgent.Domain;
using PayrollAgent.Domain.Entities;
using PayrollAgent.Domain.Payroll;

namespace PayrollAgent.Application.Payroll;

/// <summary>The month a pay run is for.</summary>
public sealed record PayMonth(int Year, int Month);

/// <param name="LopDays">Loss-of-pay days by employee id, in steps of 0.5. Leave out employees who have none.</param>
public sealed record PayRunDraftRequest(IReadOnlyDictionary<Guid, decimal>? LopDays);

/// <param name="NetPay">The net pay total you reviewed. Approval is refused if it has changed since.</param>
public sealed record ApprovePayRunRequest(decimal NetPay);

/// <summary>Totals are null for a draft, because its payslips are only worked out when it is opened.</summary>
public sealed record PayRunSummary(int Year, int Month, PayRunStatus Status, DateTimeOffset? ApprovedAt, DateTimeOffset? LockedAt,
    int? EmployeeCount, decimal? Gross, decimal? NetPay, decimal? TotalCost);

public sealed record PayRunLineResponse(Guid EmployeeId, string EmployeeCode, string EmployeeName, decimal LopDays, Payslip Payslip);

public sealed record PayRunTotals(
    decimal Gross, decimal EmployeeDeductions, decimal NetPay, decimal EmployerContributions, decimal TotalCost,
    decimal Tds, decimal ProfessionalTax, decimal PfEmployee, decimal PfEmployer, decimal EsiEmployee, decimal EsiEmployer)
{
    /// <summary>Adds up the payslips.</summary>
    public static PayRunTotals Of(IReadOnlyCollection<PayRunLine> lines)
    {
        decimal Sum(Func<Payslip, decimal> f) => lines.Sum(l => f(l.Payslip));
        return new(
            Sum(p => p.Gross), Sum(p => p.Deductions.Total), Sum(p => p.NetPay), Sum(p => p.Employer.Total),
            Sum(p => p.EmployerCost), Sum(p => p.Deductions.Tds), Sum(p => p.Deductions.ProfessionalTax),
            Sum(p => p.Deductions.Pf), Sum(p => p.Employer.Epf + p.Employer.Eps + p.Employer.Edli + p.Employer.PfAdmin),
            Sum(p => p.Deductions.Esi), Sum(p => p.Employer.Esi));
    }
}

public sealed record PayRunResponse(int Year, int Month, PayRunStatus Status, DateTimeOffset? ApprovedAt, DateTimeOffset? LockedAt,
    int EmployeeCount, PayRunTotals Totals, IReadOnlyList<PayRunLineResponse> Lines, IReadOnlyList<string> Blockers, IReadOnlyList<string> Notes)
{
    /// <summary>Combines a pay run with its payslips, whether saved or just worked out.</summary>
    /// <param name="blockers">Problems with the pay run as a whole. Those on the payslips are added to them.</param>
    /// <param name="notes">Remarks on the pay run as a whole. Those on the payslips are added to them.</param>
    public static PayRunResponse From(PayRun run, IReadOnlyCollection<PayRunLine> lines, IEnumerable<string> blockers, IEnumerable<string> notes) => new(
        run.Year, run.Month, run.Status, run.ApprovedAt, run.LockedAt, lines.Count, PayRunTotals.Of(lines),
        lines.Select(l => new PayRunLineResponse(l.EmployeeId, l.EmployeeCode, l.EmployeeName, l.LopDays, l.Payslip)).ToList(),
        [.. blockers, .. lines.SelectMany(l => l.Payslip.Blockers.Select(b => $"{l.EmployeeName}: {b}"))],
        [.. notes, .. lines.SelectMany(l => l.Payslip.Warnings.Select(w => $"{l.EmployeeName}: {w}"))]);
}
