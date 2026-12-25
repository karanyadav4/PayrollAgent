using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PayrollAgent.Application.Common;
using PayrollAgent.Infrastructure.Identity;
using PayrollAgent.Infrastructure.Persistence;

namespace PayrollAgent.Infrastructure.Auth;

public sealed class UnauthorizedException(string message) : Exception(message);

public sealed class AuthService(
    UserManager<AppUser> users,
    RoleManager<IdentityRole> roles,
    AppDbContext db,
    TokenService tokens,
    IValidator<RegisterRequest> registerValidator,
    IValidator<LoginRequest> loginValidator)
{
    /// <summary>
    /// Single-business mode: only the very first person may register, and becomes the Owner.
    /// Further users will be invited by the owner (not built yet).
    /// </summary>
    public async Task<TokenResponse> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        await registerValidator.ValidateAndThrowAsync(request, ct);
        if (await users.Users.AnyAsync(ct)) throw new ForbiddenException("Registration is closed. Ask the business owner for access.");

        if (!await roles.RoleExistsAsync(Roles.Owner)) await roles.CreateAsync(new IdentityRole(Roles.Owner));
        var user = new AppUser { FullName = request.FullName.Trim(), UserName = request.Email.Trim(), Email = request.Email.Trim() };
        var result = await users.CreateAsync(user, request.Password);
        if (!result.Succeeded)
            throw new ValidationException(result.Errors.Select(e => new FluentValidation.Results.ValidationFailure(
                e.Code.Contains("Password") ? "Password" : "Email", e.Description)));
        await users.AddToRoleAsync(user, Roles.Owner);
        var issued = tokens.Issue(user, [Roles.Owner]);
        await db.SaveChangesAsync(ct);
        return issued;
    }

    /// <summary>Checks the password and issues tokens. Five wrong attempts lock the account for 15 minutes.</summary>
    public async Task<TokenResponse> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        await loginValidator.ValidateAndThrowAsync(request, ct);
        const string failure = "Email or password is incorrect.";
        var user = await users.FindByEmailAsync(request.Email.Trim()) ?? throw new UnauthorizedException(failure);
        if (await users.IsLockedOutAsync(user)) throw new UnauthorizedException("Too many failed attempts. Try again in a few minutes.");
        if (!await users.CheckPasswordAsync(user, request.Password))
        {
            await users.AccessFailedAsync(user);
            throw new UnauthorizedException(failure);
        }
        await users.ResetAccessFailedCountAsync(user);
        var issued = tokens.Issue(user, await users.GetRolesAsync(user));
        await db.SaveChangesAsync(ct);
        return issued;
    }

    /// <summary>Swaps a refresh token for a new pair. The old refresh token stops working.</summary>
    public async Task<TokenResponse> RefreshAsync(RefreshRequest request, CancellationToken ct)
    {
        var stored = await tokens.FindActiveAsync(request.RefreshToken ?? "", ct) ?? throw new UnauthorizedException("Refresh token is invalid or expired. Log in again.");
        var user = await users.FindByIdAsync(stored.UserId) ?? throw new UnauthorizedException("User no longer exists.");
        var issued = tokens.Issue(user, await users.GetRolesAsync(user));
        tokens.Revoke(stored, issued.RefreshToken);
        await db.SaveChangesAsync(ct); // saves the new token and revokes the old one together
        return issued;
    }

    /// <summary>Revokes a refresh token. An unknown token is ignored. The access token still works until it expires.</summary>
    public async Task LogoutAsync(RefreshRequest request, CancellationToken ct)
    {
        var stored = await tokens.FindActiveAsync(request.RefreshToken ?? "", ct);
        if (stored is null) return;
        tokens.Revoke(stored);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The signed-in user's details and roles.</summary>
    public async Task<MeResponse> MeAsync(string userId, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId) ?? throw new UnauthorizedException("User no longer exists.");
        return new MeResponse(user.Id, user.FullName, user.Email ?? "", (await users.GetRolesAsync(user)).ToList(), user.BusinessId);
    }
}
