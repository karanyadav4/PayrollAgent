using FluentValidation;
using Microsoft.EntityFrameworkCore;
using PayrollAgent.Application.Abstractions;
using PayrollAgent.Application.Businesses;
using PayrollAgent.Application.Common;
using PayrollAgent.Domain;
using PayrollAgent.Domain.Entities;
using PayrollAgent.Domain.Payroll;

namespace PayrollAgent.Application.Employees;

public sealed class EmployeeService(
    IAppDbContext db,
    BusinessService businesses,
    IValidator<EmployeeRequest> validator,
    IValidator<SalaryRequest> salaryValidator,
    TimeProvider clock)
{
    private DateOnly Today => clock.TodayInIndia();

    /// <summary>Every employee, including those who have left, by employee code.</summary>
    public async Task<IReadOnlyList<EmployeeSummary>> ListAsync(CancellationToken ct)
    {
        var businessId = await businesses.RequireBusinessIdAsync(ct);
        var employees = await db.ListEmployeesAsync(businessId, ct);
        return employees.Select(e => new EmployeeSummary(e.Id, e.EmployeeCode, e.FullName, e.Designation,
            e.DateOfJoining, e.StatusOn(Today), e.SalaryOn(Today)?.Components.Gross)).ToList();
    }

    /// <summary>One employee with their salary history.</summary>
    public async Task<EmployeeResponse> GetAsync(Guid id, CancellationToken ct) =>
        EmployeeResponse.From(await LoadAsync(id, tracking: false, ct), Today);

    /// <summary>Adds an employee with a starting salary, which applies from the joining date unless another date is given.</summary>
    public async Task<EmployeeResponse> CreateAsync(EmployeeRequest request, CancellationToken ct)
    {
        request = Normalise(request);
        await validator.ValidateAsync(request, o => o.IncludeRuleSets(EmployeeRequestValidator.Create).IncludeRulesNotInRuleSet().ThrowOnFailures(), ct);
        var businessId = await businesses.RequireBusinessIdAsync(ct);
        await EnsureCodeFreeAsync(businessId, request.EmployeeCode, null, ct);

        var e = new Employee
        {
            BusinessId = businessId, EmployeeCode = request.EmployeeCode, FirstName = request.FirstName, LastName = request.LastName,
            Phone = request.Phone, AddressLine1 = request.AddressLine1, City = request.City, State = request.State,
            Pincode = request.Pincode, Designation = request.Designation, WorkState = request.WorkState,
        };
        Apply(e, request);
        var structure = new SalaryStructure { EffectiveFrom = request.Salary!.EffectiveFrom ?? request.DateOfJoining };
        Apply(structure, request.Salary);
        e.SalaryStructures.Add(structure);
        db.Employees.Add(e);
        await db.SaveChangesAsync(ct);
        return EmployeeResponse.From(e, Today);
    }

    /// <summary>Replaces an employee's details. Salary is changed separately, so that its history is kept.</summary>
    /// <remarks>
    /// Joining and exit dates can't change the days worked in an approved month: its payslips would then be wrong.
    /// </remarks>
    public async Task<EmployeeResponse> UpdateAsync(Guid id, EmployeeRequest request, CancellationToken ct)
    {
        request = Normalise(request);
        await validator.ValidateAsync(request, o => o.IncludeRuleSets(EmployeeRequestValidator.Update).IncludeRulesNotInRuleSet().ThrowOnFailures(), ct);
        return await db.InTransactionAsync(async () =>
        {
            var e = await LoadAsync(id, tracking: true, ct);
            await EnsureCodeFreeAsync(e.BusinessId, request.EmployeeCode, e.Id, ct);
            var approved = (await db.PayRuns.Where(r => r.BusinessId == e.BusinessId && r.Status != PayRunStatus.Draft)
                    .OrderBy(r => r.Year).ThenBy(r => r.Month).Select(r => new { r.Year, r.Month, r.Status }).ToListAsync(ct))
                .Select(r => (Run: r, Days: e.EmployedDaysIn(r.Year, r.Month))).ToList();
            Apply(e, request);
            if (approved.FirstOrDefault(a => a.Days != e.EmployedDaysIn(a.Run.Year, a.Run.Month)).Run is { } run)
                throw new ConflictException($"These dates change the days worked in {run.Year}-{run.Month:00}, which is already "
                    + (run.Status == PayRunStatus.Locked ? "locked." : "approved. Reopen it first."));
            e.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return EmployeeResponse.From(e, Today);
        }, ct);
    }

    /// <summary>
    /// Adds a salary revision. A revision with the same effective date replaces that one;
    /// a new date keeps the old structure for earlier months.
    /// </summary>
    /// <remarks>
    /// Refused up to the end of the last approved month: the change would look applied but never be paid.
    /// </remarks>
    public async Task<EmployeeResponse> ReviseSalaryAsync(Guid id, SalaryRequest request, CancellationToken ct)
    {
        await salaryValidator.ValidateAndThrowAsync(request, ct);
        if (request.EffectiveFrom is null)
            throw new ValidationException([new FluentValidation.Results.ValidationFailure(nameof(SalaryRequest.EffectiveFrom), "Effective date is required for a salary revision.")]);
        var date = request.EffectiveFrom.Value;
        return await db.InTransactionAsync(async () =>
        {
            var e = await LoadAsync(id, tracking: true, ct);
            var paid = await db.PayRuns.Where(r => r.BusinessId == e.BusinessId && r.Status != PayRunStatus.Draft)
                .OrderByDescending(r => r.Year).ThenByDescending(r => r.Month).Select(r => new { r.Year, r.Month }).FirstOrDefaultAsync(ct);
            if (paid is not null && date < new DateOnly(paid.Year, paid.Month, 1).AddMonths(1))
                throw new ConflictException($"The {paid.Year}-{paid.Month:00} pay run is already approved. Use a later date, or reopen it first.");
            var structure = e.SalaryStructures.SingleOrDefault(s => s.EffectiveFrom == date);
            // Adding to the tracked employee's collection is enough: EF Core inserts it and sets EmployeeId.
            if (structure is null) e.SalaryStructures.Add(structure = new() { EffectiveFrom = date });
            Apply(structure, request);
            await db.SaveChangesAsync(ct);
            return EmployeeResponse.From(e, Today);
        }, ct);
    }

    /// <summary>Gratuity on a date: by default the exit date, or today for someone who has not left.</summary>
    public async Task<GratuityResponse> GetGratuityAsync(Guid id, DateOnly? asOf, CancellationToken ct)
    {
        var e = await LoadAsync(id, tracking: false, ct);
        var date = asOf ?? e.DateOfExit ?? Today;
        var wages = e.SalaryOnOrFirst(date)?.Components.CodeWages ?? 0;
        var g = Gratuity.Calculate(e.DateOfJoining, date, wages, e.EmploymentType);
        return new(date, g.Eligible, g.Service.Years, g.Service.Months, g.Service.Days, g.CountedYears, wages, g.Amount, g.Accrued, g.Capped);
    }

    /// <summary>Loads an employee of the signed-in user's business. Anyone else's employee is reported as not found.</summary>
    private async Task<Employee> LoadAsync(Guid id, bool tracking, CancellationToken ct)
    {
        var businessId = await businesses.RequireBusinessIdAsync(ct);
        var q = db.Employees.Include(e => e.SalaryStructures).Where(e => e.Id == id && e.BusinessId == businessId);
        if (!tracking) q = q.AsNoTracking();
        return await q.SingleOrDefaultAsync(ct) ?? throw new NotFoundException("Employee not found.");
    }

    /// <summary>Throws if another employee already has the code.</summary>
    private async Task EnsureCodeFreeAsync(Guid businessId, string code, Guid? exceptId, CancellationToken ct)
    {
        if (await db.Employees.AnyAsync(e => e.BusinessId == businessId && e.EmployeeCode == code && e.Id != exceptId, ct))
            throw new ConflictException($"Employee code {code} is already used.");
    }

    /// <summary>Copies the amounts onto the salary.</summary>
    private static void Apply(SalaryStructure s, SalaryRequest r)
    {
        s.Basic = r.Basic; s.DearnessAllowance = r.DearnessAllowance; s.Hra = r.Hra; s.Conveyance = r.Conveyance;
        s.SpecialAllowance = r.SpecialAllowance; s.OtherAllowance = r.OtherAllowance; s.RestrictPfToCeiling = r.RestrictPfToCeiling;
    }

    /// <summary>Trims text, upper-cases codes, and turns blank optional fields into null.</summary>
    private static EmployeeRequest Normalise(EmployeeRequest r) => r with
    {
        EmployeeCode = r.EmployeeCode?.Trim() ?? "", FirstName = r.FirstName?.Trim() ?? "", LastName = r.LastName?.Trim() ?? "",
        State = r.State.ToCode() ?? "", WorkState = r.WorkState.ToCode() ?? "",
        Pan = r.Pan.ToCode(), BankIfsc = r.BankIfsc.ToCode(), Email = r.Email.TrimToNull(), FatherOrSpouseName = r.FatherOrSpouseName.TrimToNull(),
        AddressLine2 = r.AddressLine2.TrimToNull(), EmergencyContact = r.EmergencyContact.TrimToNull(), Department = r.Department.TrimToNull(),
        AadhaarLast4 = r.AadhaarLast4.TrimToNull(), Uan = r.Uan.TrimToNull(), EsiIpNumber = r.EsiIpNumber.TrimToNull(),
        BankAccountName = r.BankAccountName.TrimToNull(), BankAccountNumber = r.BankAccountNumber.TrimToNull(), BankName = r.BankName.TrimToNull(),
    };

    /// <summary>Copies the request onto the entity.</summary>
    private static void Apply(Employee e, EmployeeRequest r)
    {
        e.EmployeeCode = r.EmployeeCode; e.FirstName = r.FirstName; e.LastName = r.LastName; e.DateOfBirth = r.DateOfBirth;
        e.Gender = r.Gender; e.FatherOrSpouseName = r.FatherOrSpouseName; e.Email = r.Email; e.Phone = r.Phone;
        e.AddressLine1 = r.AddressLine1; e.AddressLine2 = r.AddressLine2; e.City = r.City; e.State = r.State;
        e.Pincode = r.Pincode; e.EmergencyContact = r.EmergencyContact; e.Designation = r.Designation;
        e.Department = r.Department; e.EmploymentType = r.EmploymentType; e.DateOfJoining = r.DateOfJoining;
        e.DateOfExit = r.DateOfExit; e.WorkState = r.WorkState; e.Pan = r.Pan; e.AadhaarLast4 = r.AadhaarLast4;
        e.Uan = r.Uan; e.EsiIpNumber = r.EsiIpNumber; e.TaxRegime = r.TaxRegime; e.PfOptedOut = r.PfOptedOut;
        e.BankAccountName = r.BankAccountName; e.BankAccountNumber = r.BankAccountNumber; e.BankIfsc = r.BankIfsc;
        e.BankName = r.BankName;
    }
}
