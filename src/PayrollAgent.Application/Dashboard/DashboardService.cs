using Microsoft.EntityFrameworkCore;
using PayrollAgent.Application.Abstractions;
using PayrollAgent.Application.Businesses;
using PayrollAgent.Domain;
using PayrollAgent.Domain.Payroll;

namespace PayrollAgent.Application.Dashboard;

public sealed record MissingRecords(Guid EmployeeId, string EmployeeName, IReadOnlyList<string> Missing);
public sealed record Anniversary(Guid EmployeeId, string EmployeeName, DateOnly Date, int Years, bool BecomesGratuityEligible);

public sealed record DashboardResponse(
    string BusinessName, DateOnly Today, int ActiveEmployees, int ExitedEmployees, decimal MonthlyGrossPayroll,
    decimal GratuityLiability, IReadOnlyList<MissingRecords> RecordsToComplete, IReadOnlyList<Anniversary> UpcomingAnniversaries);

public sealed class DashboardService(IAppDbContext db, BusinessService businesses, TimeProvider clock)
{
    public async Task<DashboardResponse> GetAsync(CancellationToken ct)
    {
        var businessId = await businesses.RequireBusinessIdAsync(ct);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var name = await db.Businesses.Where(b => b.Id == businessId).Select(b => b.Name).SingleAsync(ct);
        var employees = await db.Employees.AsNoTracking().Include(e => e.SalaryStructures)
            .Where(e => e.BusinessId == businessId).OrderBy(e => e.EmployeeCode).ToListAsync(ct);
        var active = employees.Where(e => e.StatusOn(today) == EmployeeStatus.Active && e.DateOfJoining <= today).ToList();

        decimal gross = 0, gratuity = 0;
        var missing = new List<MissingRecords>();
        var anniversaries = new List<Anniversary>();
        foreach (var e in active)
        {
            var s = e.SalaryOn(today);
            if (s is not null)
            {
                gross += s.Components.Gross;
                gratuity += Gratuity.Calculate(e.DateOfJoining, today, s.Components.CodeWages, e.EmploymentType).Accrued;
            }
            var gaps = new List<string>();
            if (s is null) gaps.Add("salary");
            if (e.Pan is null) gaps.Add("PAN");
            if (e.BankAccountNumber is null || e.BankIfsc is null) gaps.Add("bank account");
            if (!e.PfOptedOut && e.Uan is null) gaps.Add("UAN");
            if (gaps.Count > 0) missing.Add(new(e.Id, $"{e.FirstName} {e.LastName}", gaps));

            var years = today.Year - e.DateOfJoining.Year;
            var next = e.DateOfJoining.AddYears(years);
            if (next < today) { years++; next = e.DateOfJoining.AddYears(years); }
            if (years > 0 && next.DayNumber - today.DayNumber <= 30)
                anniversaries.Add(new(e.Id, $"{e.FirstName} {e.LastName}", next, years,
                    years == (e.EmploymentType == EmploymentType.FixedTerm ? 1 : 5)));
        }

        return new(name, today, active.Count, employees.Count(e => e.StatusOn(today) == EmployeeStatus.Exited),
            gross, gratuity, missing, anniversaries.OrderBy(a => a.Date).ToList());
    }
}
