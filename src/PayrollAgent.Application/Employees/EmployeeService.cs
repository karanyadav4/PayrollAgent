using FluentValidation;
using Microsoft.EntityFrameworkCore;
using PayrollAgent.Application.Abstractions;
using PayrollAgent.Application.Businesses;
using PayrollAgent.Application.Common;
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
    private DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

    public async Task<IReadOnlyList<EmployeeSummary>> ListAsync(CancellationToken ct)
    {
        var businessId = await businesses.RequireBusinessIdAsync(ct);
        var employees = await db.Employees.AsNoTracking().Include(e => e.SalaryStructures)
            .Where(e => e.BusinessId == businessId).OrderBy(e => e.EmployeeCode).ToListAsync(ct);
        return employees.Select(e => new EmployeeSummary(e.Id, e.EmployeeCode, $"{e.FirstName} {e.LastName}", e.Designation,
            e.DateOfJoining, e.StatusOn(Today), e.SalaryOn(Today)?.Components.Gross)).ToList();
    }

    public async Task<EmployeeResponse> GetAsync(Guid id, CancellationToken ct) =>
        EmployeeResponse.From(await LoadAsync(id, tracking: false, ct), Today);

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
        var s = request.Salary!;
        e.SalaryStructures.Add(ToStructure(s, s.EffectiveFrom ?? request.DateOfJoining));
        db.Employees.Add(e);
        await db.SaveChangesAsync(ct);
        return EmployeeResponse.From(e, Today);
    }

    public async Task<EmployeeResponse> UpdateAsync(Guid id, EmployeeRequest request, CancellationToken ct)
    {
        request = Normalise(request);
        await validator.ValidateAsync(request, o => o.IncludeRuleSets(EmployeeRequestValidator.Update).IncludeRulesNotInRuleSet().ThrowOnFailures(), ct);
        var e = await LoadAsync(id, tracking: true, ct);
        await EnsureCodeFreeAsync(e.BusinessId, request.EmployeeCode, e.Id, ct);
        Apply(e, request);
        e.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return EmployeeResponse.From(e, Today);
    }

    /// <summary>
    /// Adds a salary revision. A revision with the same effective date replaces that one;
    /// a new date keeps the old structure for earlier months.
    /// </summary>
    public async Task<EmployeeResponse> ReviseSalaryAsync(Guid id, SalaryRequest request, CancellationToken ct)
    {
        await salaryValidator.ValidateAndThrowAsync(request, ct);
        if (request.EffectiveFrom is null)
            throw new ValidationException([new FluentValidation.Results.ValidationFailure(nameof(SalaryRequest.EffectiveFrom), "Effective date is required for a salary revision.")]);
        var e = await LoadAsync(id, tracking: true, ct);
        var date = request.EffectiveFrom.Value;
        var existing = e.SalaryStructures.SingleOrDefault(s => s.EffectiveFrom == date);
        if (existing is not null)
        {
            existing.Basic = request.Basic; existing.DearnessAllowance = request.DearnessAllowance; existing.Hra = request.Hra;
            existing.Conveyance = request.Conveyance; existing.SpecialAllowance = request.SpecialAllowance;
            existing.OtherAllowance = request.OtherAllowance; existing.RestrictPfToCeiling = request.RestrictPfToCeiling;
        }
        else
        {
            // Adding to the tracked employee's collection is enough: EF Core inserts it and sets EmployeeId.
            e.SalaryStructures.Add(ToStructure(request, date));
        }
        await db.SaveChangesAsync(ct);
        return EmployeeResponse.From(e, Today);
    }

    public async Task<GratuityResponse> GetGratuityAsync(Guid id, DateOnly? asOf, CancellationToken ct)
    {
        var e = await LoadAsync(id, tracking: false, ct);
        var date = asOf ?? e.DateOfExit ?? Today;
        var wages = (e.SalaryOn(date) ?? e.SalaryStructures.MinBy(s => s.EffectiveFrom))?.Components.CodeWages ?? 0;
        var g = Gratuity.Calculate(e.DateOfJoining, date, wages, e.EmploymentType);
        return new(date, g.Eligible, g.Service.Years, g.Service.Months, g.Service.Days, g.CountedYears, wages, g.Amount, g.Accrued, g.Capped);
    }

    private async Task<Employee> LoadAsync(Guid id, bool tracking, CancellationToken ct)
    {
        var businessId = await businesses.RequireBusinessIdAsync(ct);
        var q = db.Employees.Include(e => e.SalaryStructures).Where(e => e.Id == id && e.BusinessId == businessId);
        if (!tracking) q = q.AsNoTracking();
        return await q.SingleOrDefaultAsync(ct) ?? throw new NotFoundException("Employee not found.");
    }

    private async Task EnsureCodeFreeAsync(Guid businessId, string code, Guid? exceptId, CancellationToken ct)
    {
        if (await db.Employees.AnyAsync(e => e.BusinessId == businessId && e.EmployeeCode == code && e.Id != exceptId, ct))
            throw new ConflictException($"Employee code {code} is already used.");
    }

    private static SalaryStructure ToStructure(SalaryRequest s, DateOnly effectiveFrom) => new()
    {
        EffectiveFrom = effectiveFrom, Basic = s.Basic, DearnessAllowance = s.DearnessAllowance, Hra = s.Hra,
        Conveyance = s.Conveyance, SpecialAllowance = s.SpecialAllowance, OtherAllowance = s.OtherAllowance,
        RestrictPfToCeiling = s.RestrictPfToCeiling,
    };

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string? Upper(string? s) => Blank(s)?.ToUpperInvariant();

    private static EmployeeRequest Normalise(EmployeeRequest r) => r with
    {
        EmployeeCode = r.EmployeeCode?.Trim() ?? "", FirstName = r.FirstName?.Trim() ?? "", LastName = r.LastName?.Trim() ?? "",
        State = r.State?.Trim().ToUpperInvariant() ?? "", WorkState = r.WorkState?.Trim().ToUpperInvariant() ?? "",
        Pan = Upper(r.Pan), BankIfsc = Upper(r.BankIfsc), Email = Blank(r.Email), FatherOrSpouseName = Blank(r.FatherOrSpouseName),
        AddressLine2 = Blank(r.AddressLine2), EmergencyContact = Blank(r.EmergencyContact), Department = Blank(r.Department),
        AadhaarLast4 = Blank(r.AadhaarLast4), Uan = Blank(r.Uan), EsiIpNumber = Blank(r.EsiIpNumber),
        BankAccountName = Blank(r.BankAccountName), BankAccountNumber = Blank(r.BankAccountNumber), BankName = Blank(r.BankName),
    };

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
