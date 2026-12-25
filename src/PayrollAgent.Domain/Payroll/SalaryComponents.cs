namespace PayrollAgent.Domain.Payroll;

/// <summary>Monthly salary components in rupees.</summary>
public sealed record SalaryComponents(
    decimal Basic,
    decimal DearnessAllowance = 0,
    decimal Hra = 0,
    decimal Conveyance = 0,
    decimal SpecialAllowance = 0,
    decimal OtherAllowance = 0)
{
    public decimal Gross => Basic + DearnessAllowance + Hra + Conveyance + SpecialAllowance + OtherAllowance;

    /// <summary>
    /// "Wages" under the Code on Wages / Code on Social Security (in force from 21 Nov 2025):
    /// basic + DA, and if everything else is more than half of gross, the excess is added back.
    /// In effect wages are never below half of gross. Used for PF and gratuity.
    /// This is the conservative reading most payroll providers use; have a CA confirm it.
    /// </summary>
    public decimal CodeWages
    {
        get
        {
            var core = Basic + DearnessAllowance;
            var excluded = Gross - core;
            var allowed = Gross / 2;
            return excluded > allowed ? Money.Paise(core + (excluded - allowed)) : core;
        }
    }

    /// <summary>Adds two salaries component by component.</summary>
    public static SalaryComponents operator +(SalaryComponents a, SalaryComponents b) =>
        new(a.Basic + b.Basic, a.DearnessAllowance + b.DearnessAllowance, a.Hra + b.Hra, a.Conveyance + b.Conveyance,
            a.SpecialAllowance + b.SpecialAllowance, a.OtherAllowance + b.OtherAllowance);

    /// <summary>Applies the same calculation to every component.</summary>
    public SalaryComponents Map(Func<decimal, decimal> f) =>
        new(f(Basic), f(DearnessAllowance), f(Hra), f(Conveyance), f(SpecialAllowance), f(OtherAllowance));
}
