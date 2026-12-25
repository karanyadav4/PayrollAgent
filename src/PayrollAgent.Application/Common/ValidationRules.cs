using FluentValidation;
using PayrollAgent.Domain;

namespace PayrollAgent.Application.Common;

public static class ValidationRules
{
    // Each of these accepts null, so add NotEmpty() where the field is required.

    /// <summary>Five letters, four digits, one letter.</summary>
    public static IRuleBuilderOptions<T, string?> Pan<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Matches("^[A-Z]{5}[0-9]{4}[A-Z]$").WithMessage("PAN looks wrong (e.g. ABCDE1234F).");

    /// <summary>A 10-digit Indian mobile number, without +91.</summary>
    public static IRuleBuilderOptions<T, string?> Mobile<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Matches("^[6-9][0-9]{9}$").WithMessage("Use a 10-digit mobile number.");

    /// <summary>A 6-digit PIN code.</summary>
    public static IRuleBuilderOptions<T, string?> Pincode<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Matches("^[1-9][0-9]{5}$").WithMessage("PIN code must be 6 digits.");

    /// <summary>An email address that fits its column.</summary>
    public static IRuleBuilderOptions<T, string?> Email<T>(this IRuleBuilder<T, string?> rule) =>
        rule.EmailAddress().MaximumLength(254);

    /// <summary>A two-letter code from <see cref="IndianStates"/>. Unlike the others, null fails.</summary>
    public static IRuleBuilderOptions<T, string?> IndianState<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(IndianStates.IsValid).WithMessage("Use a state code such as MH, KA or DL.");

    /// <summary>Zero or more, with at most two decimal places, and small enough for its column.</summary>
    public static IRuleBuilderOptions<T, decimal> Rupees<T>(this IRuleBuilder<T, decimal> rule) =>
        rule.GreaterThanOrEqualTo(0).PrecisionScale(12, 2, ignoreTrailingZeros: true);
}
