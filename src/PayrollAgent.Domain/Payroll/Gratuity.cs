namespace PayrollAgent.Domain.Payroll;

public sealed record ServiceLength(int Years, int Months, int Days);

public sealed record GratuityResult(
    bool Eligible,
    ServiceLength Service,
    int CountedYears,
    /// <summary>Payable if the employee left on the given date (0 when not eligible).</summary>
    decimal Amount,
    /// <summary>What the formula gives regardless of eligibility: the accrued liability.</summary>
    decimal Accrued,
    bool Capped);

/// <summary>
/// Gratuity under the Code on Social Security, 2020: 15/26 × last monthly wages × years of service.
/// Permanent staff qualify after 5 years, fixed-term staff after 1 year. A part year of more than
/// six months counts as a full year. Capped at ₹20 lakh.
/// Not modelled: death or disablement, the "4 years 240 days" judicial reading, more generous schemes.
/// </summary>
public static class Gratuity
{
    public const decimal Cap = 20_00_000m;

    /// <summary>Completed years of service needed before gratuity is payable.</summary>
    public static int QualifyingYears(EmploymentType type) => type == EmploymentType.FixedTerm ? 1 : 5;

    /// <summary>Full years, months and days between two dates. The end date itself is not counted.</summary>
    public static ServiceLength ServiceLength(DateOnly from, DateOnly to)
    {
        if (to < from) return new(0, 0, 0);
        var months = (to.Year - from.Year) * 12 + (to.Month - from.Month);
        if (from.AddMonths(months) > to) months--;
        var anchor = from.AddMonths(months);
        return new(months / 12, months % 12, to.DayNumber - anchor.DayNumber);
    }

    /// <param name="asOf">The last day worked. It counts as a day of service.</param>
    public static GratuityResult Calculate(DateOnly dateOfJoining, DateOnly asOf, decimal monthlyWages, EmploymentType type)
    {
        var service = ServiceLength(dateOfJoining, asOf.AddDays(1));
        var beyondSixMonths = service.Months > 6 || (service.Months == 6 && service.Days > 0);
        var counted = service.Years + (beyondSixMonths ? 1 : 0);
        var eligible = service.Years >= QualifyingYears(type);
        var raw = Money.Paise(monthlyWages * 15 * counted / 26);
        var accrued = Math.Min(raw, Cap);
        return new(eligible, service, counted, eligible ? accrued : 0, accrued, raw > Cap);
    }
}
