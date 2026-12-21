using FluentValidation;
using PayrollAgent.Domain;

namespace PayrollAgent.Application.Common;

public static class ValidationRules
{
    public const string Pan = "^[A-Z]{5}[0-9]{4}[A-Z]$";
    public const string Tan = "^[A-Z]{4}[0-9]{5}[A-Z]$";
    public const string Gstin = "^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z][1-9A-Z]Z[0-9A-Z]$";
    public const string Ifsc = "^[A-Z]{4}0[A-Z0-9]{6}$";
    public const string Uan = "^[0-9]{12}$";
    public const string Pincode = "^[1-9][0-9]{5}$";
    public const string Mobile = "^[6-9][0-9]{9}$";

    public static IRuleBuilderOptions<T, string?> IndianState<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(IndianStates.IsValid).WithMessage("Use a state code such as MH, KA or DL.");

    public static IRuleBuilderOptions<T, decimal> Rupees<T>(this IRuleBuilder<T, decimal> rule) =>
        rule.GreaterThanOrEqualTo(0).PrecisionScale(12, 2, ignoreTrailingZeros: true);
}
