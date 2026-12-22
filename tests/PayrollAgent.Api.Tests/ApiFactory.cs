using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using PayrollAgent.Infrastructure.Persistence;

namespace PayrollAgent.Api.Tests;

/// <summary>
/// Starts the real API against a real SQL Server test database, recreated for each test run.
/// By default it uses Windows authentication on localhost. Set PAYROLL_TEST_DB to use another server.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly DateTimeOffset Today = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);

    private readonly string _connectionString = Environment.GetEnvironmentVariable("PAYROLL_TEST_DB")
        ?? "Server=localhost;Database=PayrollAgentDb_Test;Trusted_Connection=True;TrustServerCertificate=True";

    public FakeTimeProvider Clock { get; } = new(Today);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", _connectionString);
        builder.UseSetting("Jwt:SigningKey", "test-signing-key-0123456789abcdef0123456789");
        builder.ConfigureServices(s =>
        {
            s.RemoveAll<TimeProvider>();
            s.AddSingleton<TimeProvider>(Clock);
        });
    }

    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
    }

    Task IAsyncLifetime.DisposeAsync() => Task.CompletedTask;
}
