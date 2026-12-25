using static PayrollAgent.Domain.Payroll.StatutoryRules;

namespace PayrollAgent.Domain.Payroll;

public sealed record TdsResult(decimal ProjectedAnnualGross, decimal TaxableIncome, decimal AnnualTax, decimal MonthlyTds, bool NoPanRateApplied);

/// <summary>Income tax on salary under the new regime (FY 2026-27).</summary>
public static class IncomeTax
{
    /// <summary>Tax from the slabs alone, before any rebate, surcharge or cess.</summary>
    private static decimal SlabTax(decimal taxable)
    {
        decimal tax = 0, lower = 0;
        foreach (var (upper, rate) in NewRegimeSlabs)
        {
            if (taxable <= lower) break;
            tax += (Math.Min(taxable, upper) - lower) * rate;
            lower = upper;
        }
        return tax;
    }

    /// <summary>Slab tax after the rebate and surcharge, each with marginal relief.</summary>
    private static decimal TaxBeforeCess(decimal taxable)
    {
        var tax = SlabTax(taxable);

        // Rebate up to ₹12 lakh, with marginal relief just above it.
        tax = taxable <= RebateIncomeLimit
            ? Math.Max(0, tax - Math.Min(tax, RebateMax))
            : Math.Min(tax, taxable - RebateIncomeLimit);

        // Surcharge with marginal relief: the extra tax from crossing a threshold
        // can't be more than the income above that threshold.
        for (var i = Surcharge.Length - 1; i >= 0; i--)
        {
            var (threshold, rate) = Surcharge[i];
            if (taxable <= threshold) continue;
            var lowerRate = i > 0 ? Surcharge[i - 1].Rate : 0;
            var atThreshold = SlabTax(threshold) * (1 + lowerRate);
            tax = Math.Min(tax * (1 + rate), atThreshold + (taxable - threshold));
            break;
        }
        return tax;
    }

    /// <summary>Annual tax including cess on taxable income (after the standard deduction), rounded to the rupee.</summary>
    public static decimal AnnualTaxNewRegime(decimal taxable) =>
        Money.Rupee(TaxBeforeCess(Math.Max(0, taxable)) * (1 + Cess));

    /// <summary>
    /// Monthly TDS: project the year's salary, work out the year's tax, and spread what is still
    /// due evenly over the months left (including this one).
    /// </summary>
    public static TdsResult MonthlyTds(decimal ytdGross, decimal ytdTds, decimal currentGross,
        decimal futureMonthlyGross, int remainingMonths, bool hasPan)
    {
        var projected = ytdGross + currentGross + futureMonthlyGross * (remainingMonths - 1);
        var taxable = Math.Max(0, projected - StandardDeduction);
        var annualTax = AnnualTaxNewRegime(taxable);
        var monthly = Math.Max(0, Money.Rupee((annualTax - ytdTds) / remainingMonths));

        var noPanApplied = false;
        if (!hasPan && annualTax > 0)
        {
            var noPan = Money.Rupee(currentGross * NoPanTdsRate);
            if (noPan > monthly) { monthly = noPan; noPanApplied = true; }
        }
        return new(projected, taxable, annualTax, monthly, noPanApplied);
    }
}
