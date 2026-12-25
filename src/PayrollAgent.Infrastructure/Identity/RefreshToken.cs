namespace PayrollAgent.Infrastructure.Identity;

/// <summary>A refresh token. Only a SHA-256 hash is stored, never the token itself.</summary>
public class RefreshToken
{
    public Guid Id { get; set; }
    public required string UserId { get; set; }
    public required string TokenHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    /// <summary>Set when the token was rotated, to the hash of the token that replaced it.</summary>
    public string? ReplacedByHash { get; set; }

    /// <summary>True if it has been neither revoked nor expired.</summary>
    public bool IsActive(DateTimeOffset now) => RevokedAt is null && ExpiresAt > now;
}
