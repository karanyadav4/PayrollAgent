namespace PayrollAgent.Application.Abstractions;

/// <summary>The signed-in user making the request.</summary>
public interface ICurrentUser
{
    string UserId { get; }
    /// <summary>The business the user belongs to, or null before the business profile is set up.</summary>
    Task<Guid?> GetBusinessIdAsync(CancellationToken ct = default);
    Task SetBusinessIdAsync(Guid businessId, CancellationToken ct = default);
}
