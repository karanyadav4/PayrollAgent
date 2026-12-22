using PayrollAgent.Domain.Payroll;

namespace PayrollAgent.Domain.Tests;

public class PayslipCalculatorTests
{
    private static DateOnly D(string s) => DateOnly.Parse(s);

    private static readonly PayslipEmployee Asha = new(
        DateOfBirth: D("1992-05-10"), DateOfJoining: D("2019-09-01"), DateOfExit: null,
        Gender: Gender.Female, WorkState: "MH", TaxRegime: TaxRegime.New, PfOptedOut: false, HasPan: true);

    private static PayslipInput Input(SalaryComponents salary, PayslipEmployee? emp = null, int year = 2026, int month = 12) =>
        new(year, month, emp ?? Asha, salary);

    [Fact]
    public void PF_ceiling_is_15000_before_and_25000_after_September_2026()
    {
        Assert.Equal(15_000, StatutoryRules.PfCeiling(2026, 8));
        Assert.Equal(25_000, StatutoryRules.PfCeiling(2026, 10));
    }

    [Fact]
    public void PF_ceiling_is_prorated_by_days_in_September_2026()
    {
        // 16 days at 15,000 + 14 days at 25,000 → 19,666.67 → 19,667
        Assert.Equal(19_667, StatutoryRules.PfCeiling(2026, 9));
    }

    [Fact]
    public void Maharashtra_60000_gross_with_low_basic_in_December_2026()
    {
        // Basic 25,000 + HRA 20,000 + Special 15,000 = 60,000. Wages (50% rule) 30,000, PF wage capped at 25,000.
        // Employee PF 3,000. EPS 8.33% of 25,000 = 2,082.50 → 2,083. Employer EPF 917. EDLI 125, admin 125.
        // No ESI (above 21,000). PT (female, above 25,000) 200.
        // TDS: Apr–Nov paid 4,00,000; projected 4,00,000 + 4 × 60,000 = 6,40,000; taxable 5,65,000 → rebate → 0.
        var p = PayslipCalculator.Calculate(Input(new(Basic: 25_000, Hra: 20_000, SpecialAllowance: 15_000)) with { YtdGross = 4_00_000 });
        Assert.Equal(31, p.PayableDays);
        Assert.Equal(60_000, p.Gross);
        Assert.Equal(25_000, p.PfWage);
        Assert.Equal(new Deductions(3_000, 0, 200, 0), p.Deductions);
        Assert.Equal(new EmployerContributions(917, 2_083, 125, 125, 0), p.Employer);
        Assert.Equal(56_800, p.NetPay);
        Assert.Equal(63_250, p.EmployerCost);
        Assert.Equal(5_65_000, p.Tds!.TaxableIncome);
        Assert.Empty(p.Blockers);
    }

    [Fact]
    public void Telangana_20000_gross_covered_by_ESI()
    {
        // Wages 10,000 (exactly half of gross). PF 1,200; EPS 833; EPF 367; EDLI 50; admin 50.
        // ESI 150 employee, 650 employer. PT (15,001–20,000) 150. Net 18,500.
        var emp = Asha with { WorkState = "TG", Gender = Gender.Male };
        var p = PayslipCalculator.Calculate(Input(new(Basic: 10_000, Hra: 6_000, SpecialAllowance: 4_000), emp));
        Assert.True(p.EsiCovered);
        Assert.Equal(new Deductions(1_200, 150, 150, 0), p.Deductions);
        Assert.Equal(new EmployerContributions(367, 833, 50, 50, 650), p.Employer);
        Assert.Equal(18_500, p.NetPay);
    }

    [Fact]
    public void Prorates_a_mid_month_joiner_with_a_loss_of_pay_day()
    {
        // Joined 11 Dec: 21 days employed, 1 LOP → 20 of 31. Basic 31,000 → 20,000; HRA 15,500 → 10,000.
        var emp = Asha with { DateOfJoining = D("2026-12-11") };
        var p = PayslipCalculator.Calculate(Input(new(Basic: 31_000, Hra: 15_500), emp) with { LopDays = 1 });
        Assert.Equal(21, p.DaysEmployed);
        Assert.Equal(20, p.PayableDays);
        Assert.Equal(20_000, p.Earnings.Basic);
        Assert.Equal(10_000, p.Earnings.Hra);
        Assert.Equal(30_000, p.Gross);
        Assert.Equal(2_400, p.Deductions.Pf);
    }

    [Fact]
    public void Uses_the_blended_ceiling_in_September_2026()
    {
        var p = PayslipCalculator.Calculate(Input(new(Basic: 30_000), month: 9));
        Assert.Equal(19_667, p.PfWage);
        Assert.Equal(2_360, p.Deductions.Pf);
    }

    [Fact]
    public void Charges_PF_on_full_wages_when_the_restriction_is_off()
    {
        var p = PayslipCalculator.Calculate(Input(new(Basic: 40_000)) with { RestrictPfToCeiling = false });
        Assert.Equal(4_800, p.Deductions.Pf);
        Assert.Equal(2_083, p.Employer.Eps); // EPS stays on the ceiling
        Assert.Equal(4_800 - 2_083, p.Employer.Epf);
    }

    [Fact]
    public void Skips_PF_for_an_excluded_employee()
    {
        var p = PayslipCalculator.Calculate(Input(new(Basic: 40_000), Asha with { PfOptedOut = true }));
        Assert.Equal(0, p.Deductions.Pf);
        Assert.Equal(0, p.Employer.Total);
    }

    [Fact]
    public void Whole_employer_share_goes_to_EPF_from_age_58()
    {
        var p = PayslipCalculator.Calculate(Input(new(Basic: 25_000), Asha with { DateOfBirth = D("1966-01-15") }));
        Assert.Equal(0, p.Employer.Eps);
        Assert.Equal(3_000, p.Employer.Epf);
    }

    [Fact]
    public void Keeps_ESI_until_the_period_ends_after_a_raise()
    {
        var p = PayslipCalculator.Calculate(Input(new(Basic: 22_000), Asha with { WorkState = "DL" }) with { EsiCoveredEarlierInPeriod = true });
        Assert.True(p.EsiCovered);
        Assert.Equal(165, p.Deductions.Esi);
        Assert.Contains(p.Warnings, w => w.Contains("contribution period"));
    }

    [Fact]
    public void Charges_300_PT_in_February_in_Maharashtra()
    {
        var p = PayslipCalculator.Calculate(Input(new(Basic: 30_000), Asha with { Gender = Gender.Male }, 2027, 2));
        Assert.Equal(300, p.Deductions.ProfessionalTax);
    }

    [Fact]
    public void Flags_unconfigured_PT_state_and_old_regime_as_blockers()
    {
        var p = PayslipCalculator.Calculate(Input(new(Basic: 30_000), Asha with { WorkState = "KL", TaxRegime = TaxRegime.Old }));
        Assert.Equal(2, p.Blockers.Count);
        Assert.Null(p.Tds);
    }

    [Fact]
    public void Pays_nothing_for_a_month_before_joining()
    {
        var p = PayslipCalculator.Calculate(Input(new(Basic: 30_000), Asha with { DateOfJoining = D("2027-01-05") }));
        Assert.Equal(0, p.Gross);
        Assert.Equal(0, p.NetPay);
        Assert.Equal(0, p.Employer.Total);
    }

    [Fact]
    public void Deducts_monthly_TDS_for_a_high_earner()
    {
        // ₹2,00,000 a month from April: annual tax 2,92,500 → 24,375 a month
        var p = PayslipCalculator.Calculate(Input(new(Basic: 1_00_000, Hra: 50_000, SpecialAllowance: 50_000), Asha with { WorkState = "DL" }, 2026, 4));
        Assert.Equal(24_375, p.Deductions.Tds);
    }
}
