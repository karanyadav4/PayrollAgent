using System.Security.Claims;
using PayrollAgent.Infrastructure.Auth;

namespace PayrollAgent.Api.Endpoints;

public static class AuthEndpoints
{
    public static RouteGroupBuilder MapAuthEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/auth").WithTags("Auth");

        g.MapPost("/register", (RegisterRequest r, AuthService auth, CancellationToken ct) => auth.RegisterAsync(r, ct))
            .AllowAnonymous().WithSummary("Create the owner account (only allowed once)");
        g.MapPost("/login", (LoginRequest r, AuthService auth, CancellationToken ct) => auth.LoginAsync(r, ct))
            .AllowAnonymous().WithSummary("Log in and get an access token and a refresh token");
        g.MapPost("/refresh", (RefreshRequest r, AuthService auth, CancellationToken ct) => auth.RefreshAsync(r, ct))
            .AllowAnonymous().WithSummary("Swap a refresh token for a new token pair");
        g.MapPost("/logout", async (RefreshRequest r, AuthService auth, CancellationToken ct) =>
            {
                await auth.LogoutAsync(r, ct);
                return Results.NoContent();
            })
            .AllowAnonymous().WithSummary("Revoke a refresh token");
        g.MapGet("/me", (ClaimsPrincipal user, AuthService auth, CancellationToken ct) =>
                auth.MeAsync(user.FindFirstValue("sub")!, ct))
            .WithSummary("Who am I");
        return api;
    }
}
