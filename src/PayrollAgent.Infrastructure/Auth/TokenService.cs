using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using PayrollAgent.Infrastructure.Identity;
using PayrollAgent.Infrastructure.Persistence;

namespace PayrollAgent.Infrastructure.Auth;

/// <remarks>
/// Token lifetimes always use the real system clock, never the injectable business clock,
/// because the JWT middleware validates expiry against real time.
/// </remarks>
public sealed class TokenService(AppDbContext db, IOptions<JwtOptions> options)
{
    private readonly JwtOptions _opt = options.Value;
    private static readonly TimeProvider clock = TimeProvider.System;

    /// <summary>The key that signs access tokens and checks them.</summary>
    public static SymmetricSecurityKey SigningKey(JwtOptions o) => new(Encoding.UTF8.GetBytes(o.SigningKey));

    /// <summary>Hashes a refresh token for storage. A fast hash is fine because the token is random, unlike a password.</summary>
    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>Creates a short-lived access token and a new refresh token. The caller must save, so other changes go in the same transaction.</summary>
    public TokenResponse Issue(AppUser user, IList<string> roles)
    {
        var now = clock.GetUtcNow();
        var accessExpires = now.AddMinutes(_opt.AccessTokenMinutes);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id),
            new(JwtRegisteredClaimNames.Email, user.Email ?? ""),
            new(JwtRegisteredClaimNames.Name, user.FullName),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));

        var access = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _opt.Issuer,
            Audience = _opt.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = accessExpires.UtcDateTime,
            SigningCredentials = new SigningCredentials(SigningKey(_opt), SecurityAlgorithms.HmacSha256),
        });

        var refresh = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        var refreshExpires = now.AddDays(_opt.RefreshTokenDays);
        db.RefreshTokens.Add(new RefreshToken { UserId = user.Id, TokenHash = Hash(refresh), ExpiresAt = refreshExpires, CreatedAt = now });

        return new TokenResponse(access, accessExpires, refresh, refreshExpires);
    }

    /// <summary>
    /// Finds an active refresh token. If a token that was already rotated is presented again,
    /// it has probably been stolen, so every token for that user is revoked.
    /// </summary>
    public async Task<RefreshToken?> FindActiveAsync(string token, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var stored = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == Hash(token), ct);
        if (stored is null) return null;
        if (stored.ReplacedByHash is not null)
        {
            await db.RefreshTokens.Where(t => t.UserId == stored.UserId && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
            return null;
        }
        return stored.IsActive(now) ? stored : null;
    }

    /// <summary>Marks a token as used up. The caller must save.</summary>
    public void Revoke(RefreshToken token, string? replacedByToken = null)
    {
        token.RevokedAt = clock.GetUtcNow();
        token.ReplacedByHash = replacedByToken is null ? null : Hash(replacedByToken);
    }
}
