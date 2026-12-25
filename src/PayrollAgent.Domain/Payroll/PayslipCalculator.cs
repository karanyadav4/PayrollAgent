using static PayrollAgent.Domain.Payroll.StatutoryRules;

namespace PayrollAgent.Domain.Payroll;

public sealed record PayslipEmployee(
    DateOnly DateOfBirth,
    DateOnly DateOfJoining,
    DateOnly? DateOfExit,
    Gender Gender,
    string WorkState,
    TaxRegime TaxRegime,
    bool PfOptedOut,
    bool HasPan);

/// <summary>A monthly salary and the date it starts.</summary>
public sealed record SalaryPeriod(DateOnly From, SalaryComponents Salary);

public sealed record PayslipInput(
    int Year,
    int Month,
    PayslipEmployee Employee,
    /// <summary>The full monthly salaries in force during the month, oldest first. More than one if it changed part way through.</summary>
    IReadOnlyList<SalaryPeriod> Salaries,
    bool RestrictPfToCeiling = true,
    decimal LopDays = 0,
    /// <summary>True if the employee was covered by ESI earlier in this contribution period.</summary>
    bool EsiCoveredEarlierInPeriod = false,
    decimal YtdGross = 0,
    decimal YtdTds = 0);

public sealed record Deductions(decimal Pf, decimal Esi, decimal ProfessionalTax, decimal Tds)
{
    public decimal Total => Pf + Esi + ProfessionalTax + Tds;
}

public sealed record EmployerContributions(decimal Epf, decimal Eps, decimal Edli, decimal PfAdmin, decimal Esi)
{
    public decimal Total => Epf + Eps + Edli + PfAdmin + Esi;
}

/// <summary>A worked-out payslip. Saved as it is when a pay run is approved.</summary>
public sealed record Payslip
{
    public required int Year { get; init; }
    public required int Month { get; init; }
    public required int DaysInMonth { get; init; }
    public required int DaysEmployed { get; init; }
    public required decimal PayableDays { get; init; }
    public required SalaryComponents Earnings { get; init; }
    public required decimal Gross { get; init; }
    public required Deductions Deductions { get; init; }
    public required EmployerContributions Employer { get; init; }
    public required decimal NetPay { get; init; }
    public required decimal EmployerCost { get; init; }
    public required decimal PfWage { get; init; }
    public required bool EsiCovered { get; init; }
    public TdsResult? Tds { get; init; }
    public required IReadOnlyList<string> Warnings { get; init; }
    public required IReadOnlyList<string> Blockers { get; init; }
}

/// <summary>Works out one employee's payslip for one month.</summary>
public static class PayslipCalculator
{
    /// <summary>Position in the financial year: April is 1, March is 12.</summary>
    public static int FinancialYearMonthIndex(int month) => month >= 4 ? month - 3 : month + 9;

    /// <summary>The year a month's financial year starts in: 2026 for April 2026 to March 2027.</summary>
    public static int FinancialYearStart(int year, int month) => month >= 4 ? year : year - 1;

    /// <summary>Age in completed years on a date.</summary>
    private static int AgeOn(DateOnly dob, DateOnly date)
    {
        var age = date.Year - dob.Year;
        if (date < dob.AddYears(age)) age--;
        return age;
    }

    /// <summary>Works out earnings, then PF, ESI, professional tax and TDS on them, then net pay and employer cost.</summary>
    public static Payslip Calculate(PayslipInput input)
    {
        // "salary" is the latest one: what the employee earns from here on.
        var (year, month, emp, salary) = (input.Year, input.Month, input.Employee, input.Salaries[^1].Salary);
        var warnings = new List<string>();
        var blockers = new List<string>();

        // Days
        var dim = DateTime.DaysInMonth(year, month);
        var monthStart = new DateOnly(year, month, 1);
        var monthEnd = new DateOnly(year, month, dim);
        var first = emp.DateOfJoining > monthStart ? emp.DateOfJoining : monthStart;
        var last = emp.DateOfExit is { } exit && exit < monthEnd ? exit : monthEnd;
        var daysEmployed = last < first ? 0 : last.DayNumber - first.DayNumber + 1;
        var lop = Math.Clamp(input.LopDays, 0, daysEmployed);
        if (input.LopDays > daysEmployed) warnings.Add($"Loss-of-pay days capped at {daysEmployed}, the days employed this month.");
        var payableDays = daysEmployed - lop;

        // Earnings: each salary counts for the days it was in force, then each component is prorated and rounded
        // to the rupee. Loss-of-pay days have no dates, so they are taken evenly across the days employed.
        // Days before the first salary are paid at that salary.
        var weighted = new SalaryComponents(0);
        for (var i = 0; i < input.Salaries.Count; i++)
        {
            var from = i == 0 || input.Salaries[i].From < first ? first : input.Salaries[i].From;
            var next = i + 1 < input.Salaries.Count ? input.Salaries[i + 1].From : last.AddDays(1);
            var days = Math.Max(0, next.DayNumber - from.DayNumber);
            weighted += input.Salaries[i].Salary.Map(c => c * days);
        }
        var earnings = weighted.Map(c => daysEmployed == 0 ? 0 : Money.Rupee(c * payableDays / (daysEmployed * dim)));
        var gross = earnings.Gross;

        // Provident Fund
        decimal pf = 0, epf = 0, eps = 0, edli = 0, pfAdmin = 0, pfWage = 0;
        if (!emp.PfOptedOut && gross > 0)
        {
            var ceiling = PfCeiling(year, month);
            var wages = earnings.CodeWages;
            var capped = Math.Min(wages, ceiling);
            pfWage = input.RestrictPfToCeiling ? capped : wages;
            pf = Money.Rupee(pfWage * PfEmployeeRate);
            var employerTotal = Money.Rupee(pfWage * PfEmployerRate);
            var epsEligible = AgeOn(emp.DateOfBirth, monthStart) < EpsMaxAge;
            eps = epsEligible ? Money.Rupee(capped * EpsRate) : 0;
            epf = employerTotal - eps;
            edli = Money.Rupee(capped * EdliRate);
            pfAdmin = Money.Rupee(pfWage * PfAdminRate);
            if (!epsEligible) warnings.Add("Aged 58 or over: the employer's whole 12% goes to EPF, none to EPS.");
        }

        // ESI
        var esiCovered = gross > 0 && (input.Salaries.Any(s => s.Salary.Gross <= EsiWageCeiling) || input.EsiCoveredEarlierInPeriod);
        decimal esiEmployee = 0, esiEmployer = 0;
        if (esiCovered)
        {
            var lowDailyWage = payableDays > 0 && gross / payableDays <= EsiEmployeeExemptDailyWage;
            esiEmployee = lowDailyWage ? 0 : Money.CeilRupee(gross * EsiEmployeeRate);
            esiEmployer = Money.CeilRupee(gross * EsiEmployerRate);
            if (salary.Gross > EsiWageCeiling)
                warnings.Add("Salary is above ₹21,000 but ESI continues until the end of the current contribution period.");
        }

        // Professional tax
        decimal pt = 0;
        if (ProfessionalTax.TryGetValue(emp.WorkState, out var rule))
        {
            pt = gross > 0 ? rule.Amount(gross, month, emp.Gender) : 0;
            if (!rule.Verified) warnings.Add($"Professional tax table for {emp.WorkState} still needs checking against the state notification.");
        }
        else if (!NoProfessionalTaxStates.Contains(emp.WorkState))
        {
            blockers.Add($"Professional tax for {emp.WorkState} is not configured yet; none was deducted.");
        }

        // TDS
        TdsResult? tds = null;
        if (emp.TaxRegime == TaxRegime.Old)
        {
            blockers.Add("Old tax regime is not supported yet; no TDS was calculated.");
        }
        else
        {
            // Months of pay left this financial year, including this one: up to March, or the month they leave.
            var remaining = 12 - FinancialYearMonthIndex(month) + 1;
            if (emp.DateOfExit is { } lastDay)
                remaining = Math.Clamp((lastDay.Year - year) * 12 + lastDay.Month - month + 1, 1, remaining);
            tds = IncomeTax.MonthlyTds(input.YtdGross, input.YtdTds, gross, salary.Gross, remaining, emp.HasPan);
            if (tds.NoPanRateApplied) warnings.Add("No PAN on record, so TDS is at least 20% of gross.");
        }

        var deductions = new Deductions(pf, esiEmployee, pt, tds?.MonthlyTds ?? 0);
        var employer = new EmployerContributions(epf, eps, edli, pfAdmin, esiEmployer);
        var net = gross - deductions.Total;
        if (net < 0) blockers.Add("Deductions are more than gross pay.");

        return new Payslip
        {
            Year = year, Month = month, DaysInMonth = dim, DaysEmployed = daysEmployed, PayableDays = payableDays,
            Earnings = earnings, Gross = gross, Deductions = deductions, Employer = employer, NetPay = net,
            EmployerCost = gross + employer.Total, PfWage = pfWage, EsiCovered = esiCovered, Tds = tds,
            Warnings = warnings, Blockers = blockers,
        };
    }
}
