using System.Data;
using System.Text.Json;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using PayrollAgent.Application.Abstractions;
using PayrollAgent.Domain.Entities;
using PayrollAgent.Infrastructure.Identity;

namespace PayrollAgent.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<AppUser>(options), IAppDbContext
{
    public DbSet<Business> Businesses => Set<Business>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<SalaryStructure> SalaryStructures => Set<SalaryStructure>();
    public DbSet<PayRun> PayRuns => Set<PayRun>();
    public DbSet<PayRunLine> PayRunLines => Set<PayRunLine>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    /// <inheritdoc/>
    public Task<T> InTransactionAsync<T>(Func<Task<T>> work, CancellationToken ct) =>
        Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            ChangeTracker.Clear(); // a retry must not see what the failed attempt loaded or changed
            await using var transaction = await Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var result = await work();
            await transaction.CommitAsync(ct);
            return result;
        });

    /// <summary>Defaults for every entity: money is decimal(12,2) and enums are stored by name.</summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<decimal>().HavePrecision(12, 2);
        builder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(32);
    }

    /// <summary>Column lengths, indexes and relationships.</summary>
    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        // Guid ids are left to EF Core, which generates them on the client in SQL Server's
        // sequential order (like NEWSEQUENTIALID). Random Guid.NewGuid() values, and even
        // Guid v7, would fragment the clustered index because SQL Server sorts uniqueidentifier
        // by its last bytes first.

        b.Entity<Business>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.LegalName).HasMaxLength(160);
            e.Property(x => x.Pan).HasMaxLength(10);
            e.Property(x => x.Tan).HasMaxLength(10);
            e.Property(x => x.Gstin).HasMaxLength(15);
            e.Property(x => x.AddressLine1).HasMaxLength(200);
            e.Property(x => x.AddressLine2).HasMaxLength(200);
            e.Property(x => x.City).HasMaxLength(80);
            e.Property(x => x.State).HasMaxLength(2);
            e.Property(x => x.Pincode).HasMaxLength(6);
            e.Property(x => x.Email).HasMaxLength(254);
            e.Property(x => x.Phone).HasMaxLength(10);
            e.Property(x => x.PfEstablishmentCode).HasMaxLength(30);
            e.Property(x => x.EsiEmployerCode).HasMaxLength(30);
            e.Property(x => x.PtRegistrationNumber).HasMaxLength(40);
            e.HasMany(x => x.Employees).WithOne(x => x.Business).HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Employee>(e =>
        {
            e.HasIndex(x => new { x.BusinessId, x.EmployeeCode }).IsUnique();
            e.Property(x => x.EmployeeCode).HasMaxLength(20);
            e.Property(x => x.FirstName).HasMaxLength(60);
            e.Property(x => x.LastName).HasMaxLength(60);
            e.Property(x => x.FatherOrSpouseName).HasMaxLength(120);
            e.Property(x => x.Email).HasMaxLength(254);
            e.Property(x => x.Phone).HasMaxLength(10);
            e.Property(x => x.AddressLine1).HasMaxLength(200);
            e.Property(x => x.AddressLine2).HasMaxLength(200);
            e.Property(x => x.City).HasMaxLength(80);
            e.Property(x => x.State).HasMaxLength(2);
            e.Property(x => x.Pincode).HasMaxLength(6);
            e.Property(x => x.EmergencyContact).HasMaxLength(120);
            e.Property(x => x.Designation).HasMaxLength(80);
            e.Property(x => x.Department).HasMaxLength(80);
            e.Property(x => x.WorkState).HasMaxLength(2);
            e.Property(x => x.Pan).HasMaxLength(10);
            e.Property(x => x.AadhaarLast4).HasMaxLength(4);
            e.Property(x => x.Uan).HasMaxLength(12);
            e.Property(x => x.EsiIpNumber).HasMaxLength(10);
            e.Property(x => x.BankAccountName).HasMaxLength(120);
            e.Property(x => x.BankAccountNumber).HasMaxLength(18);
            e.Property(x => x.BankIfsc).HasMaxLength(11);
            e.Property(x => x.BankName).HasMaxLength(80);
            e.HasMany(x => x.SalaryStructures).WithOne().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<SalaryStructure>(e =>
        {
            e.HasIndex(x => new { x.EmployeeId, x.EffectiveFrom }).IsUnique();
            e.Ignore(x => x.Components);
        });

        b.Entity<PayRun>(e =>
        {
            e.HasIndex(x => new { x.BusinessId, x.Year, x.Month }).IsUnique();
            e.Property(x => x.ApprovedByUserId).HasMaxLength(450);
            e.Property(x => x.LockedByUserId).HasMaxLength(450);
            e.Property(x => x.LopDays).HasConversion(
                days => JsonSerializer.Serialize(days, JsonSerializerOptions.Default),
                json => JsonSerializer.Deserialize<Dictionary<Guid, decimal>>(json, JsonSerializerOptions.Default)!,
                new ValueComparer<Dictionary<Guid, decimal>>((x, y) => x!.Count == y!.Count && !x.Except(y).Any(), x => x.Count, x => new(x)));
            e.HasOne<Business>().WithMany().HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.PayRunId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<PayRunLine>(e =>
        {
            e.HasIndex(x => new { x.PayRunId, x.EmployeeId }).IsUnique();
            e.Property(x => x.EmployeeCode).HasMaxLength(20);
            e.Property(x => x.EmployeeName).HasMaxLength(121); // first name, space, last name
            e.ComplexProperty(x => x.Payslip, p =>
            {
                p.ComplexProperty(x => x.Earnings);
                p.ComplexProperty(x => x.Deductions);
                p.ComplexProperty(x => x.Employer);
                p.ComplexProperty(x => x.Tds);
            });
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<AppUser>(e =>
        {
            e.Property(x => x.FullName).HasMaxLength(80);
            e.HasOne<Business>().WithMany().HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<RefreshToken>(e =>
        {
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => x.UserId);
            e.Property(x => x.TokenHash).HasMaxLength(64);
            e.Property(x => x.ReplacedByHash).HasMaxLength(64);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
