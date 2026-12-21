using FluentValidation;
using PayrollAgent.Application.Common;
using PayrollAgent.Domain;
using PayrollAgent.Domain.Entities;
using PayrollAgent.Domain.Payroll;

namespace PayrollAgent.Application.Employees;

public sealed record SalaryRequest(
    DateOnly? EffectiveFrom,
    decimal Basic,
    decimal DearnessAllowance = 0,
    decimal Hra = 0,
    decimal Conveyance = 0,
    decimal SpecialAllowance = 0,
    decimal OtherAllowance = 0,
    bool RestrictPfToCeiling = true);

public sealed record EmployeeRequest(
    string EmployeeCode,
    string FirstName,
    string LastName,
    DateOnly DateOfBirth,
    Gender Gender,
    string? FatherOrSpouseName,
    string? Email,
    string Phone,
    string AddressLine1,
    string? AddressLine2,
    string City,
    string State,
    string Pincode,
    string? EmergencyContact,
    string Designation,
    string? Department,
    EmploymentType EmploymentType,
    DateOnly DateOfJoining,
    DateOnly? DateOfExit,
    string WorkState,
    string? Pan,
    string? AadhaarLast4,
    string? Uan,
    string? EsiIpNumber,
    TaxRegime TaxRegime,
    bool PfOptedOut,
    string? BankAccountName,
    string? BankAccountNumber,
    string? BankIfsc,
    string? BankName,
    /// <summary>Required when creating. To change salary later, use POST /api/employees/{id}/salary.</summary>
    SalaryRequest? Salary);

public sealed record SalaryResponse(
    Guid Id, DateOnly EffectiveFrom, decimal Basic, decimal DearnessAllowance, decimal Hra, decimal Conveyance,
    decimal SpecialAllowance, decimal OtherAllowance, bool RestrictPfToCeiling, decimal Gross, decimal WagesForPfAndGratuity)
{
    public static SalaryResponse From(SalaryStructure s) => new(
        s.Id, s.EffectiveFrom, s.Basic, s.DearnessAllowance, s.Hra, s.Conveyance, s.SpecialAllowance, s.OtherAllowance,
        s.RestrictPfToCeiling, s.Components.Gross, s.Components.CodeWages);
}

public sealed record EmployeeSummary(
    Guid Id, string EmployeeCode, string FullName, string Designation, DateOnly DateOfJoining, EmployeeStatus Status, decimal? MonthlyGross);

public sealed record EmployeeResponse(
    Guid Id, string EmployeeCode, string FirstName, string LastName, DateOnly DateOfBirth, Gender Gender,
    string? FatherOrSpouseName, string? Email, string Phone, string AddressLine1, string? AddressLine2, string City,
    string State, string Pincode, string? EmergencyContact, string Designation, string? Department,
    EmploymentType EmploymentType, DateOnly DateOfJoining, DateOnly? DateOfExit, EmployeeStatus Status, string WorkState,
    string? Pan, string? AadhaarLast4, string? Uan, string? EsiIpNumber, TaxRegime TaxRegime, bool PfOptedOut,
    string? BankAccountName, string? BankAccountNumber, string? BankIfsc, string? BankName,
    SalaryResponse? CurrentSalary, IReadOnlyList<SalaryResponse> SalaryHistory)
{
    public static EmployeeResponse From(Employee e, DateOnly today)
    {
        var history = e.SalaryStructures.OrderByDescending(s => s.EffectiveFrom).Select(SalaryResponse.From).ToList();
        var current = e.SalaryOn(today) ?? e.SalaryStructures.MinBy(s => s.EffectiveFrom);
        return new(e.Id, e.EmployeeCode, e.FirstName, e.LastName, e.DateOfBirth, e.Gender, e.FatherOrSpouseName, e.Email,
            e.Phone, e.AddressLine1, e.AddressLine2, e.City, e.State, e.Pincode, e.EmergencyContact, e.Designation,
            e.Department, e.EmploymentType, e.DateOfJoining, e.DateOfExit, e.StatusOn(today), e.WorkState, e.Pan,
            e.AadhaarLast4, e.Uan, e.EsiIpNumber, e.TaxRegime, e.PfOptedOut, e.BankAccountName, e.BankAccountNumber,
            e.BankIfsc, e.BankName, current is null ? null : SalaryResponse.From(current), history);
    }
}

public sealed record GratuityResponse(
    DateOnly AsOf, bool Eligible, int ServiceYears, int ServiceMonths, int ServiceDays, int CountedYears,
    decimal MonthlyWages, decimal AmountPayable, decimal AccruedLiability, bool Capped);

public sealed class SalaryRequestValidator : AbstractValidator<SalaryRequest>
{
    public SalaryRequestValidator()
    {
        RuleFor(x => x.Basic).GreaterThan(0).PrecisionScale(12, 2, true);
        RuleFor(x => x.DearnessAllowance).Rupees();
        RuleFor(x => x.Hra).Rupees();
        RuleFor(x => x.Conveyance).Rupees();
        RuleFor(x => x.SpecialAllowance).Rupees();
        RuleFor(x => x.OtherAllowance).Rupees();
    }
}

public sealed class EmployeeRequestValidator : AbstractValidator<EmployeeRequest>
{
    public const string Create = "create";
    public const string Update = "update";

    public EmployeeRequestValidator(IValidator<SalaryRequest> salaryValidator)
    {
        RuleFor(x => x.EmployeeCode).NotEmpty().MaximumLength(20);
        RuleFor(x => x.FirstName).NotEmpty().MaximumLength(60);
        RuleFor(x => x.LastName).NotEmpty().MaximumLength(60);
        RuleFor(x => x.DateOfBirth).NotEmpty();
        RuleFor(x => x.Gender).IsInEnum();
        RuleFor(x => x.Email).EmailAddress().When(x => x.Email is not null);
        RuleFor(x => x.Phone).NotEmpty().Matches(ValidationRules.Mobile).WithMessage("Use a 10-digit mobile number.");
        RuleFor(x => x.AddressLine1).NotEmpty().MaximumLength(200);
        RuleFor(x => x.City).NotEmpty().MaximumLength(80);
        RuleFor(x => x.State).IndianState();
        RuleFor(x => x.Pincode).NotEmpty().Matches(ValidationRules.Pincode).WithMessage("PIN code must be 6 digits.");
        RuleFor(x => x.Designation).NotEmpty().MaximumLength(80);
        RuleFor(x => x.EmploymentType).IsInEnum();
        RuleFor(x => x.DateOfJoining).GreaterThan(x => x.DateOfBirth).WithMessage("Joining date must be after date of birth.");
        RuleFor(x => x.DateOfExit).GreaterThanOrEqualTo(x => x.DateOfJoining).When(x => x.DateOfExit is not null)
            .WithMessage("Exit date can't be before joining date.");
        RuleFor(x => x.WorkState).IndianState();
        RuleFor(x => x.Pan).Matches(ValidationRules.Pan).When(x => x.Pan is not null).WithMessage("PAN looks wrong (e.g. ABCDE1234F).");
        RuleFor(x => x.AadhaarLast4).Matches("^[0-9]{4}$").When(x => x.AadhaarLast4 is not null)
            .WithMessage("Send only the last 4 digits of Aadhaar. The full number is not stored.");
        RuleFor(x => x.Uan).Matches(ValidationRules.Uan).When(x => x.Uan is not null).WithMessage("UAN is 12 digits.");
        RuleFor(x => x.EsiIpNumber).Matches("^[0-9]{10}$").When(x => x.EsiIpNumber is not null).WithMessage("ESI IP number is 10 digits.");
        RuleFor(x => x.TaxRegime).IsInEnum();
        RuleFor(x => x.BankAccountNumber).Matches("^[0-9]{9,18}$").When(x => x.BankAccountNumber is not null)
            .WithMessage("Account number is 9 to 18 digits.");
        RuleFor(x => x.BankIfsc).Matches(ValidationRules.Ifsc).When(x => x.BankIfsc is not null).WithMessage("IFSC looks wrong (e.g. HDFC0001234).");

        RuleSet(Create, () =>
        {
            RuleFor(x => x.Salary).NotNull().WithMessage("Salary is required when adding an employee.");
            RuleFor(x => x.Salary!).SetValidator(salaryValidator).When(x => x.Salary is not null);
        });
        RuleSet(Update, () =>
        {
            RuleFor(x => x.Salary).Null().WithMessage("To change salary, use POST /api/employees/{id}/salary so history is kept.");
        });
    }
}
