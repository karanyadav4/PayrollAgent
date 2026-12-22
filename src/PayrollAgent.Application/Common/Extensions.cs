using Microsoft.EntityFrameworkCore;
using PayrollAgent.Application.Abstractions;
using PayrollAgent.Domain.Entities;

namespace PayrollAgent.Application.Common;

internal static class Extensions
{
    private static readonly TimeSpan IndiaOffset = new(5, 30, 0);

    /// <summary>Today's date in India. The UTC date is a day behind until 05:30.</summary>
    public static DateOnly TodayInIndia(this TimeProvider clock) =>
        DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(IndiaOffset).DateTime);

    /// <summary>Trims, and turns blank text into null.</summary>
    public static string? TrimToNull(this string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>Trims and upper-cases a code such as a PAN, and turns blank text into null.</summary>
    public static string? ToCode(this string? s) => s.TrimToNull()?.ToUpperInvariant();

    /// <summary>All employees of a business with their salary history, by employee code. Read-only.</summary>
    public static Task<List<Employee>> ListEmployeesAsync(this IAppDbContext db, Guid businessId, CancellationToken ct) =>
        db.Employees.AsNoTracking().Include(e => e.SalaryStructures)
            .Where(e => e.BusinessId == businessId).OrderBy(e => e.EmployeeCode).ToListAsync(ct);
}
