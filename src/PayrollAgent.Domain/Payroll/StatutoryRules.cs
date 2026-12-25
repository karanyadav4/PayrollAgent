namespace PayrollAgent.Domain.Payroll;

/// <summary>
/// Every statutory rate and limit the engine uses, in one place so a rule change is a one-file update.
/// Researched December 2026. Have a CA confirm these before paying real salaries (see docs/MVP-SPEC.md).
/// </summary>
public static class StatutoryRules
{
    /// <summary>
    /// The financial year these rules cover (2026 means April 2026 to March 2027). Pay runs for any other
    /// year are refused. Change it only after checking every rule in this file for the new year.
    /// </summary>
    public const int FinancialYear = 2026;

    // ---------------------------------------------------------------- Provident Fund
    /// <summary>The PF wage ceiling rose from ₹15,000 to ₹25,000 with effect from 17 Sep 2026.</summary>
    public static readonly DateOnly PfCeilingChangeDate = new(2026, 9, 17);
    public const decimal PfCeilingBefore = 15_000m;
    public const decimal PfCeilingAfter = 25_000m;

    public const decimal PfEmployeeRate = 0.12m;
    public const decimal PfEmployerRate = 0.12m;
    /// <summary>Part of the employer's 12% that goes to EPS, on wages up to the ceiling.</summary>
    public const decimal EpsRate = 0.0833m;
    public const decimal EdliRate = 0.005m;
    public const decimal PfAdminRate = 0.005m;
    /// <summary>Employer EPS contributions stop once the member turns 58.</summary>
    public const int EpsMaxAge = 58;

    /// <summary>
    /// PF wage ceiling for a month. September 2026 straddles the change, so it is prorated by days
    /// (1–16 at ₹15,000, 17–30 at ₹25,000) and rounded to the rupee.
    /// </summary>
    public static decimal PfCeiling(int year, int month)
    {
        var key = year * 100 + month;
        var changeKey = PfCeilingChangeDate.Year * 100 + PfCeilingChangeDate.Month;
        if (key < changeKey) return PfCeilingBefore;
        if (key > changeKey) return PfCeilingAfter;
        var days = DateTime.DaysInMonth(year, month);
        var daysBefore = PfCeilingChangeDate.Day - 1;
        return Money.Rupee((PfCeilingBefore * daysBefore + PfCeilingAfter * (days - daysBefore)) / days);
    }

    // ---------------------------------------------------------------- ESI
    public const decimal EsiWageCeiling = 21_000m;
    public const decimal EsiEmployeeRate = 0.0075m;
    public const decimal EsiEmployerRate = 0.0325m;
    /// <summary>Employees whose average daily wage is up to this pay no employee share.</summary>
    public const decimal EsiEmployeeExemptDailyWage = 176m;

    /// <summary>ESI contribution periods run April–September and October–March.</summary>
    public static int EsiPeriodStartMonth(int month) => month is >= 4 and <= 9 ? 4 : 10;

    // ---------------------------------------------------------------- Income tax, new regime, FY 2026-27
    public const decimal StandardDeduction = 75_000m;

    /// <summary>(upper limit of slab, rate). The last slab has no upper limit.</summary>
    public static readonly (decimal Upper, decimal Rate)[] NewRegimeSlabs =
    [
        (4_00_000m, 0m), (8_00_000m, 0.05m), (12_00_000m, 0.10m), (16_00_000m, 0.15m),
        (20_00_000m, 0.20m), (24_00_000m, 0.25m), (decimal.MaxValue, 0.30m),
    ];

    /// <summary>No tax up to this taxable income (rebate up to ₹60,000), with marginal relief above it.</summary>
    public const decimal RebateIncomeLimit = 12_00_000m;
    public const decimal RebateMax = 60_000m;

    /// <summary>(income above which it applies, rate). Capped at 25% in the new regime.</summary>
    public static readonly (decimal Threshold, decimal Rate)[] Surcharge =
    [
        (50_00_000m, 0.10m), (1_00_00_000m, 0.15m), (2_00_00_000m, 0.25m),
    ];

    public const decimal Cess = 0.04m;
    /// <summary>TDS rate when the employee has no PAN, if higher than the normal rate.</summary>
    public const decimal NoPanTdsRate = 0.20m;

    // ---------------------------------------------------------------- Professional tax (monthly)
    public sealed record PtRule(Func<decimal, int, Gender, decimal> Amount, bool Verified);

    /// <summary>The amount for the first band that the gross fits in.</summary>
    private static decimal Slab((decimal UpTo, decimal Amount)[] table, decimal gross)
    {
        foreach (var (upTo, amount) in table)
            if (gross <= upTo) return amount;
        return table[^1].Amount;
    }

    public static readonly IReadOnlyDictionary<string, PtRule> ProfessionalTax = new Dictionary<string, PtRule>
    {
        ["MH"] = new((gross, month, gender) => gender == Gender.Female
            ? gross <= 25_000m ? 0 : month == 2 ? 300 : 200
            : gross <= 7_500m ? 0 : gross <= 10_000m ? 175 : month == 2 ? 300 : 200, Verified: true),
        ["KA"] = new((gross, month, _) => gross < 25_000m ? 0 : month == 2 ? 300 : 200, Verified: false),
        ["TG"] = new((gross, _, _) => Slab([(15_000m, 0), (20_000m, 150), (decimal.MaxValue, 200)], gross), Verified: true),
        ["AP"] = new((gross, _, _) => Slab([(14_999m, 0), (19_999m, 150), (decimal.MaxValue, 200)], gross), Verified: true),
        ["WB"] = new((gross, _, _) => Slab([(10_000m, 0), (15_000m, 110), (25_000m, 130), (40_000m, 150), (decimal.MaxValue, 200)], gross), Verified: true),
        ["GJ"] = new((gross, _, _) => Slab([(11_999m, 0), (decimal.MaxValue, 200)], gross), Verified: false),
    };

    /// <summary>States and UTs that levy no professional tax on salaries.</summary>
    public static readonly IReadOnlySet<string> NoProfessionalTaxStates =
        new HashSet<string> { "AN", "AR", "CH", "DH", "DL", "GA", "HP", "HR", "LA", "LD", "RJ", "UP", "UT" };
}
