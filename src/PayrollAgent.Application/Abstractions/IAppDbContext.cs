using Microsoft.EntityFrameworkCore;
using PayrollAgent.Domain.Entities;

namespace PayrollAgent.Application.Abstractions;

public interface IAppDbContext
{
    DbSet<Business> Businesses { get; }
    DbSet<Employee> Employees { get; }
    DbSet<SalaryStructure> SalaryStructures { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
