using PayrollAgent.Application.Abstractions;
using PayrollAgent.Application.Businesses;
using PayrollAgent.Application.Common;
using PayrollAgent.Domain.Entities;
using PayrollAgent.Domain.Payroll;

namespace PayrollAgent.Application.Payroll;

public sealed record PayRunPreviewRequest(int Year, int Month, IReadOnlyDictionary<Guid, decimal>? LopDays);

public sealed record PayRunLine(Guid EmployeeId, string EmployeeCode, string EmployeeName, decimal LopDays, Payslip Payslip);

public sealed record PayRunTotals(
    decimal Gross, decimal EmployeeDeductions, decimal NetPay, decimal EmployerContributions, decimal TotalCost,
    decimal Tds, decimal ProfessionalTax, decimal PfEmployee, decimal PfEmployer, decimal EsiEmployee, decimal EsiEmployer);

public sealed record PayRunPreviewResponse(int Year, int Month, int EmployeeCount, PayRunTotals Totals,
    IReadOnlyList<PayRunLine> Lines, IReadOnlyList<string> Blockers, IReadOnlyList<string> Notes);

/// <summary>
/// Works out a month's payroll for every employee on the books that month. Nothing is saved.
/// Pay runs are not stored yet, so year-to-date figures (for TDS) and ESI coverage are rebuilt by
/// running the engine for each earlier month of the financial year, assuming full pay with no
/// loss-of-pay days. Once pay runs are saved and locked, the saved figures should be used instead.
/// </summary>
public sealed class PayRunService(IAppDbContext db, BusinessService businesses)
{
    /// <summary>Works out the payslips and totals for a month, and lists anything that needs fixing first.</summary>
    public async Task<PayRunPreviewResponse> PreviewAsync(PayRunPreviewRequest request, CancellationToken ct)
    {
        const int fy = StatutoryRules.FinancialYear;
        if (request.Month is < 1 or > 12 || PayslipCalculator.FinancialYearStart(request.Year, request.Month) != fy)
            throw new FluentValidation.ValidationException([new("Month", $"Payroll rules are set up for April {fy} to March {fy + 1} only.")]);
        var businessId = await businesses.RequireBusinessIdAsync(ct);
        var lop = request.LopDays ?? new Dictionary<Guid, decimal>();
        if (lop.Values.Any(v => v < 0 || v > 31 || v % 0.5m != 0))
            throw new FluentValidation.ValidationException([new("LopDays", "Loss-of-pay days must be between 0 and 31, in steps of 0.5.")]);

        var employees = (await db.ListEmployeesAsync(businessId, ct))
            .Where(e => e.EmployedDuring(request.Year, request.Month)).ToList();

        var unknown = lop.Keys.Except(employees.Select(e => e.Id)).ToList();
        if (unknown.Count > 0) throw new NotFoundException($"Not on the books this month: {string.Join(", ", unknown)}.");

        var lines = new List<PayRunLine>();
        foreach (var e in employees)
        {
            var slip = Compute(e, request.Year, request.Month, lop.GetValueOrDefault(e.Id));
            if (slip is not null) lines.Add(new(e.Id, e.EmployeeCode, e.FullName, lop.GetValueOrDefault(e.Id), slip));
        }

        decimal Sum(Func<Payslip, decimal> f) => lines.Sum(l => f(l.Payslip));
        var totals = new PayRunTotals(
            Sum(p => p.Gross), Sum(p => p.Deductions.Total), Sum(p => p.NetPay), Sum(p => p.Employer.Total),
            Sum(p => p.EmployerCost), Sum(p => p.Deductions.Tds), Sum(p => p.Deductions.ProfessionalTax),
            Sum(p => p.Deductions.Pf), Sum(p => p.Employer.Epf + p.Employer.Eps + p.Employer.Edli + p.Employer.PfAdmin),
            Sum(p => p.Deductions.Esi), Sum(p => p.Employer.Esi));

        var blockers = lines.SelectMany(l => l.Payslip.Blockers.Select(b => $"{l.EmployeeName}: {b}")).ToList();
        var notes = lines.SelectMany(l => l.Payslip.Warnings.Select(w => $"{l.EmployeeName}: {w}")).ToList();
        foreach (var e in employees.Where(e => lines.All(l => l.EmployeeId != e.Id)))
            blockers.Add($"{e.FullName}: no salary structure in force this month.");

        return new(request.Year, request.Month, lines.Count, totals, lines, blockers, notes);
    }

    /// <summary>One employee's payslip, after running the earlier months of the financial year. Null if they have no salary that month.</summary>
    private static Payslip? Compute(Employee e, int year, int month, decimal lopDays)
    {
        var fyStart = PayslipCalculator.FinancialYearStart(year, month);
        decimal ytdGross = 0, ytdTds = 0;
        var esiCovered = false;

        for (var i = 1; i <= PayslipCalculator.FinancialYearMonthIndex(month); i++)
        {
            var m = (i + 2) % 12 + 1; // 1 → April … 12 → March
            var y = m >= 4 ? fyStart : fyStart + 1;
            if (m == StatutoryRules.EsiPeriodStartMonth(m)) esiCovered = false;
            var isTarget = y == year && m == month;
            if (!isTarget && !e.EmployedDuring(y, m)) continue;

            var monthEnd = new DateOnly(y, m, DateTime.DaysInMonth(y, m));
            var salaries = e.SalariesDuring(new DateOnly(y, m, 1), e.DateOfExit < monthEnd ? e.DateOfExit.Value : monthEnd);
            if (salaries.Count == 0) continue;

            var slip = PayslipCalculator.Calculate(new PayslipInput(
                y, m,
                new PayslipEmployee(e.DateOfBirth, e.DateOfJoining, e.DateOfExit, e.Gender, e.WorkState, e.TaxRegime, e.PfOptedOut, e.Pan is not null),
                salaries.Select(s => new SalaryPeriod(s.EffectiveFrom, s.Components)).ToList(), salaries[^1].RestrictPfToCeiling, isTarget ? lopDays : 0, esiCovered, ytdGross, ytdTds));

            if (isTarget) return slip;
            ytdGross += slip.Gross;
            ytdTds += slip.Deductions.Tds;
            if (slip.EsiCovered) esiCovered = true;
        }
        return null;
    }
}
