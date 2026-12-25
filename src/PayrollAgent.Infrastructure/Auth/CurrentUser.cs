using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using PayrollAgent.Application.Abstractions;
using PayrollAgent.Infrastructure.Persistence;

namespace PayrollAgent.Infrastructure.Auth;

public sealed class CurrentUser(IHttpContextAccessor http, AppDbContext db) : ICurrentUser
{
    private Guid? _businessId;
    private bool _loaded;

    public string UserId =>
        http.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? http.HttpContext?.User.FindFirstValue("sub")
        ?? throw new UnauthorizedException("Not signed in.");

    /// <inheritdoc/>
    public async Task<Guid?> GetBusinessIdAsync(CancellationToken ct = default)
    {
        if (_loaded) return _businessId;
        var id = UserId;
        _businessId = await db.Users.Where(u => u.Id == id).Select(u => u.BusinessId).SingleOrDefaultAsync(ct);
        _loaded = true;
        return _businessId;
    }

    /// <inheritdoc/>
    public async Task SetBusinessIdAsync(Guid businessId, CancellationToken ct = default)
    {
        var id = UserId;
        (await db.Users.SingleAsync(u => u.Id == id, ct)).BusinessId = businessId;
        _businessId = businessId;
        _loaded = true;
    }
}
