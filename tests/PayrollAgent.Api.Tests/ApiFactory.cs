using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using PayrollAgent.Infrastructure.Persistence;

namespace PayrollAgent.Api.Tests;

/// <summary>
/// Starts the real API against a real SQL Server. Each test class gets its own database, dropped
/// afterwards, so classes can run in parallel. By default it uses LocalDB.
/// Set PAYROLL_TEST_DB to use another server.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    /// <summary>01:30 on 21 Dec 2026 in India, but still 20 Dec in UTC, so using the wrong "today" fails tests.</summary>
    public static readonly DateTimeOffset Now = new(2026, 12, 20, 20, 0, 0, TimeSpan.Zero);

    private readonly string _connectionString = UniqueDatabase(Environment.GetEnvironmentVariable("PAYROLL_TEST_DB")
        ?? @"Server=(localdb)\MSSQLLocalDB;Database=PayrollAgentDb_Test;Trusted_Connection=True;TrustServerCertificate=True");

    private static string UniqueDatabase(string connectionString)
    {
        var b = new SqlConnectionStringBuilder(connectionString);
        b.InitialCatalog += $"_{Guid.NewGuid():N}";
        return b.ConnectionString;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", _connectionString);
        // Every test request comes from the same address, so the real limits would get in the way.
        builder.UseSetting("RateLimits:AuthPerMinute", "1000");
        builder.UseSetting("RateLimits:ApiPerMinute", "1000");
        builder.UseSetting("Jwt:SigningKey", "test-signing-key-0123456789abcdef0123456789");
        builder.ConfigureServices(s =>
        {
            s.RemoveAll<TimeProvider>();
            s.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
        });
    }

    public Task InitializeAsync() => WithDbAsync(db => db.Database.MigrateAsync());

    async Task IAsyncLifetime.DisposeAsync()
    {
        await WithDbAsync(db => db.Database.EnsureDeletedAsync());
        await base.DisposeAsync();
    }

    private async Task WithDbAsync(Func<AppDbContext, Task> action)
    {
        using var scope = Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private readonly SemaphoreSlim _ownerLock = new(1, 1);

    /// <summary>Registers the owner the first time it is called, and logs in after that.</summary>
    public async Task<JsonNode> SignInOwnerAsync(HttpClient client)
    {
        await _ownerLock.WaitAsync();
        try
        {
            var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "owner@example.com", password = "a-long-passphrase" });
            if (login.StatusCode == HttpStatusCode.OK) return await login.JsonAsync();
            var reg = await client.PostAsJsonAsync("/api/v1/auth/register", new { fullName = "Karan Owner", email = "owner@example.com", password = "a-long-passphrase" });
            return await reg.JsonAsync(HttpStatusCode.OK);
        }
        finally { _ownerLock.Release(); }
    }

    /// <summary>A client signed in as the owner, with the business profile set up.</summary>
    public async Task<HttpClient> CreateOwnerClientAsync()
    {
        var client = CreateClient();
        client.UseToken(await SignInOwnerAsync(client));
        await client.PostAsJsonAsync("/api/v1/business", TestData.Business()); // 409 when it already exists
        return client;
    }

    /// <summary>The same API and database, but a SQL command fails when the function returns an exception for it.</summary>
    public WebApplicationFactory<Program> FailingWhen(Func<string, Exception?> failure) =>
        WithWebHostBuilder(b => b.ConfigureTestServices(s =>
            s.ConfigureDbContext<AppDbContext>(o => o.AddInterceptors(new FailingCommands(failure)))));

    private sealed class FailingCommands(Func<string, Exception?> failure) : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken ct = default) =>
            failure(command.CommandText) is { } ex ? throw ex : ValueTask.FromResult(result);

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<int> result, CancellationToken ct = default) =>
            failure(command.CommandText) is { } ex ? throw ex : ValueTask.FromResult(result);
    }
}

internal static class HttpExtensions
{
    /// <summary>Reads the body, and shows it if the status is not the expected one.</summary>
    public static async Task<JsonNode> JsonAsync(this HttpResponseMessage r, HttpStatusCode? expected = null)
    {
        var body = await r.Content.ReadAsStringAsync();
        if (expected is not null) Assert.True(expected == r.StatusCode, $"Expected {expected}, got {r.StatusCode}: {body}");
        return JsonNode.Parse(body)!;
    }

    public static void UseToken(this HttpClient client, JsonNode tokens) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens["accessToken"]!.GetValue<string>());
}
