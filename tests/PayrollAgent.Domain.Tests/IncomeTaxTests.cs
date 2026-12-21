using PayrollAgent.Domain.Payroll;

namespace PayrollAgent.Domain.Tests;

public class IncomeTaxTests
{
    private static decimal L(decimal lakh) => lakh * 1_00_000;

    [Theory]
    [InlineData(4)]
    [InlineData(5.65)]
    [InlineData(12)]
    public void No_tax_up_to_12_lakh_because_of_the_rebate(decimal lakh) =>
        Assert.Equal(0, IncomeTax.AnnualTaxNewRegime(L(lakh)));

    [Fact]
    public void Marginal_relief_just_above_12_lakh()
    {
        // Slab tax on 12.1L is 61,500 but relief caps it at 10,000; + 4% cess
        Assert.Equal(10_400, IncomeTax.AnnualTaxNewRegime(L(12.1m)));
    }

    [Fact]
    public void Slabs_plus_cess_on_23_25_lakh()
    {
        // 20,000 + 40,000 + 60,000 + 80,000 + 81,250 = 2,81,250; + 4% = 2,92,500
        Assert.Equal(2_92_500, IncomeTax.AnnualTaxNewRegime(L(23.25m)));
    }

    [Fact]
    public void Ten_percent_surcharge_above_50_lakh()
    {
        // 3,00,000 + 30% of 36L = 13,80,000; +10% = 15,18,000; +4% = 15,78,720
        Assert.Equal(15_78_720, IncomeTax.AnnualTaxNewRegime(L(60)));
    }

    [Fact]
    public void Surcharge_marginal_relief_just_above_50_lakh()
    {
        // Tax at 50L is 10,80,000; at 50.1L capped at 10,90,000; + 4%
        Assert.Equal(11_33_600, IncomeTax.AnnualTaxNewRegime(L(50.1m)));
    }

    [Fact]
    public void Spreads_the_years_tax_evenly_from_April()
    {
        var r = IncomeTax.MonthlyTds(0, 0, 2_00_000, 2_00_000, 12, hasPan: true);
        Assert.Equal(L(24), r.ProjectedAnnualGross);
        Assert.Equal(L(23.25m), r.TaxableIncome);
        Assert.Equal(24_375, r.MonthlyTds);
    }

    [Fact]
    public void Catches_up_after_a_mid_year_raise()
    {
        // 8 months at 1.5L with no TDS; raise to 2L for the last 4. Projected 20L, taxable 19.25L:
        // 20k + 40k + 60k + 65k = 1,85,000 + 4% = 1,92,400; / 4 = 48,100
        var r = IncomeTax.MonthlyTds(L(12), 0, 2_00_000, 2_00_000, 4, hasPan: true);
        Assert.Equal(1_92_400, r.AnnualTax);
        Assert.Equal(48_100, r.MonthlyTds);
    }

    [Fact]
    public void Deducts_20_percent_without_PAN_when_tax_is_due()
    {
        var r = IncomeTax.MonthlyTds(0, 0, 1_50_000, 1_50_000, 12, hasPan: false);
        Assert.True(r.NoPanRateApplied);
        Assert.Equal(30_000, r.MonthlyTds);
    }

    [Fact]
    public void Deducts_nothing_without_PAN_when_no_tax_is_due()
    {
        var r = IncomeTax.MonthlyTds(0, 0, 50_000, 50_000, 12, hasPan: false);
        Assert.Equal(0, r.MonthlyTds);
    }
}
