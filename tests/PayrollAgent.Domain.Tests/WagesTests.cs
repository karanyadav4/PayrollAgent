using PayrollAgent.Domain.Payroll;

namespace PayrollAgent.Domain.Tests;

public class WagesTests
{
    [Fact]
    public void Uses_basic_plus_DA_when_it_is_at_least_half_of_gross()
    {
        var s = new SalaryComponents(Basic: 30_000, Hra: 15_000, SpecialAllowance: 5_000);
        Assert.Equal(50_000, s.Gross);
        Assert.Equal(30_000, s.CodeWages);
    }

    [Fact]
    public void Tops_wages_up_to_half_of_gross_when_basic_is_too_low()
    {
        // Gross 50,000, basic 15,000: excluded 35,000, allowed 25,000, add back 10,000
        var s = new SalaryComponents(Basic: 15_000, Hra: 20_000, SpecialAllowance: 15_000);
        Assert.Equal(25_000, s.CodeWages);
    }

    [Fact]
    public void Counts_DA_as_wages()
    {
        var s = new SalaryComponents(Basic: 10_000, DearnessAllowance: 5_000, Hra: 5_000);
        Assert.Equal(15_000, s.CodeWages);
    }
}
