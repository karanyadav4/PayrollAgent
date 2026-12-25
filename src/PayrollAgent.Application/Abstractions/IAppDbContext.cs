using Microsoft.EntityFrameworkCore;
using PayrollAgent.Domain.Entities;

namespace PayrollAgent.Application.Abstractions;

public interface IAppDbContext
{
    DbSet<Business> Businesses { get; }
    DbSet<Employee> Employees { get; }
    DbSet<SalaryStructure> SalaryStructures { get; }
    DbSet<PayRun> PayRuns { get; }
    DbSet<PayRunLine> PayRunLines { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);

    /// <summary>
    /// Runs the work in one serializable transaction, so what it reads can't change before it saves. After a
    /// temporary failure or deadlock it runs again from the start, so the work must be safe to repeat and must
    /// load its own entities. Use it when a rule depends on other rows. Otherwise one SaveChanges is enough.
    /// </summary>
    Task<T> InTransactionAsync<T>(Func<Task<T>> work, CancellationToken ct);
}
