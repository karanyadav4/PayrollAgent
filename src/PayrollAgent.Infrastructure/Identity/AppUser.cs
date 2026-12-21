using Microsoft.AspNetCore.Identity;

namespace PayrollAgent.Infrastructure.Identity;

public class AppUser : IdentityUser
{
    public required string FullName { get; set; }
    /// <summary>The business this user belongs to. Null until the business profile is set up.</summary>
    public Guid? BusinessId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public static class Roles
{
    public const string Owner = "Owner";
}
