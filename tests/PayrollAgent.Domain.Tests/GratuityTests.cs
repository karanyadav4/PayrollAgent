using PayrollAgent.Domain.Payroll;

namespace PayrollAgent.Domain.Tests;

public class GratuityTests
{
    private static DateOnly D(string s) => DateOnly.Parse(s);

    [Fact]
    public void Service_length_counts_years_months_and_days()
    {
        Assert.Equal(new ServiceLength(6, 7, 5), Gratuity.ServiceLength(D("2020-01-15"), D("2026-08-20")));
        Assert.Equal(new ServiceLength(0, 1, 1), Gratuity.ServiceLength(D("2020-01-31"), D("2020-03-01")));
    }

    [Fact]
    public void Permanent_employee_past_five_years_gets_15_26ths_per_year()
    {
        // 7 years 3 months → 7 years. 26,000 × 15/26 × 7 = 1,05,000
        var r = Gratuity.Calculate(D("2019-09-01"), D("2026-12-01"), 26_000, EmploymentType.Permanent);
        Assert.True(r.Eligible);
        Assert.Equal(7, r.CountedYears);
        Assert.Equal(1_05_000, r.Amount);
    }

    [Fact]
    public void Part_year_above_six_months_counts_as_a_full_year()
    {
        var r = Gratuity.Calculate(D("2020-04-01"), D("2026-12-01"), 26_000, EmploymentType.Permanent);
        Assert.Equal(7, r.CountedYears); // 6 years 8 months
    }

    [Fact]
    public void Exactly_six_months_does_not_round_up()
    {
        var r = Gratuity.Calculate(D("2020-06-01"), D("2026-11-30"), 26_000, EmploymentType.Permanent);
        Assert.Equal(6, r.CountedYears);
    }

    [Theory]
    [InlineData("2025-11-29", false)]
    [InlineData("2025-11-30", true)] // the last day worked counts, so this is five full years
    public void Five_years_are_complete_on_the_day_before_the_anniversary(string lastDay, bool eligible)
    {
        var r = Gratuity.Calculate(D("2020-12-01"), D(lastDay), 26_000, EmploymentType.Permanent);
        Assert.Equal(eligible, r.Eligible);
    }

    [Fact]
    public void Under_five_years_is_not_payable_but_still_accrues()
    {
        var r = Gratuity.Calculate(D("2023-01-01"), D("2026-12-01"), 52_000, EmploymentType.Permanent);
        Assert.False(r.Eligible);
        Assert.Equal(0, r.Amount);
        Assert.Equal(1_20_000, r.Accrued); // 52,000 × 15/26 × 4
    }

    [Fact]
    public void Fixed_term_employee_qualifies_after_one_year()
    {
        var r = Gratuity.Calculate(D("2025-10-01"), D("2026-12-01"), 26_000, EmploymentType.FixedTerm);
        Assert.True(r.Eligible);
        Assert.Equal(15_000, r.Amount);
    }

    [Fact]
    public void Is_capped_at_20_lakh()
    {
        var r = Gratuity.Calculate(D("1990-01-01"), D("2026-12-01"), 5_00_000, EmploymentType.Permanent);
        Assert.Equal(Gratuity.Cap, r.Amount);
        Assert.True(r.Capped);
    }
}
