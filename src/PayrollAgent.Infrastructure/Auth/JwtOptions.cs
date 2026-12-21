using System.ComponentModel.DataAnnotations;

namespace PayrollAgent.Infrastructure.Auth;

public sealed class JwtOptions
{
    public const string Section = "Jwt";

    [Required] public string Issuer { get; set; } = "PayrollAgent";
    [Required] public string Audience { get; set; } = "PayrollAgent";
    /// <summary>HMAC-SHA256 signing key, at least 32 bytes. Keep it out of source control.</summary>
    [Required, MinLength(32)] public string SigningKey { get; set; } = "";
    [Range(1, 120)] public int AccessTokenMinutes { get; set; } = 15;
    [Range(1, 90)] public int RefreshTokenDays { get; set; } = 14;
}
