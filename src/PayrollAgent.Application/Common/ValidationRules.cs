using FluentValidation;
using PayrollAgent.Domain;

namespace PayrollAgent.Application.Common;

public static class ValidationRules
{
    // Each of these accepts null, so add NotEmpty() where the field is required.

    public static IRuleBuilderOptions<T, string?> Pan<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Matches("^[A-Z]{5}[0-9]{4}[A-Z]$").WithMessage("PAN looks wrong (e.g. ABCDE1234F).");

    public static IRuleBuilderOptions<T, string?> Mobile<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Matches("^[6-9][0-9]{9}$").WithMessage("Use a 10-digit mobile number.");

    public static IRuleBuilderOptions<T, string?> Pincode<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Matches("^[1-9][0-9]{5}$").WithMessage("PIN code must be 6 digits.");

    public static IRuleBuilderOptions<T, string?> Email<T>(this IRuleBuilder<T, string?> rule) =>
        rule.EmailAddress().MaximumLength(254);

    public static IRuleBuilderOptions<T, string?> IndianState<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(IndianStates.IsValid).WithMessage("Use a state code such as MH, KA or DL.");

    public static IRuleBuilderOptions<T, decimal> Rupees<T>(this IRuleBuilder<T, decimal> rule) =>
        rule.GreaterThanOrEqualTo(0).PrecisionScale(12, 2, ignoreTrailingZeros: true);
}
