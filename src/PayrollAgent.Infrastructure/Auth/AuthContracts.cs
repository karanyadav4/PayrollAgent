using FluentValidation;

namespace PayrollAgent.Infrastructure.Auth;

public sealed record RegisterRequest(string FullName, string Email, string Password);
public sealed record LoginRequest(string Email, string Password);
public sealed record RefreshRequest(string RefreshToken);

public sealed record TokenResponse(string AccessToken, DateTimeOffset AccessTokenExpiresAt, string RefreshToken, DateTimeOffset RefreshTokenExpiresAt, string TokenType = "Bearer");

public sealed record MeResponse(string Id, string FullName, string Email, IReadOnlyList<string> Roles, Guid? BusinessId);

public sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    /// <summary>Sets the rules for each field.</summary>
    public RegisterRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(80);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(10);
    }
}

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    /// <summary>Only checks that both fields are there, so a failed login gives nothing away.</summary>
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty();
        RuleFor(x => x.Password).NotEmpty();
    }
}
