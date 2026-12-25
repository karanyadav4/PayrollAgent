using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using PayrollAgent.Infrastructure.Persistence;

namespace PayrollAgent.Api.Tests;

/// <summary>Versioned routes, rate limits, and what happens when the database fails part way.</summary>
public class ResilienceTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Routes_without_a_version_do_not_exist()
    {
        var client = await factory.CreateOwnerClientAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/employees")).StatusCode);
    }

    [Theory]
    [InlineData("RateLimits:AuthPerMinute", "/api/v1/auth/login")]
    [InlineData("RateLimits:ApiPerMinute", "/api/v1/employees")]
    public async Task Requests_over_the_limit_get_429_and_when_to_retry(string setting, string path)
    {
        var token = (await factory.CreateOwnerClientAsync()).DefaultRequestHeaders.Authorization;
        using var limited = factory.WithWebHostBuilder(b => b.UseSetting(setting, "2"));
        var client = limited.CreateClient();
        client.DefaultRequestHeaders.Authorization = token;
        Task<HttpResponseMessage> Send() => path.EndsWith("login")
            ? client.PostAsJsonAsync(path, new { email = "nobody@example.com", password = "wrong" })
            : client.GetAsync(path);

        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await Send()).StatusCode);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await Send()).StatusCode);
        var refused = await Send();
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.InRange(refused.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 1, 60);

        // The limits are separate: using one up leaves the other alone.
        var other = path.EndsWith("login") ? "/api/v1/auth/me" : "/api/v1/auth/logout";
        var response = path.EndsWith("login") ? await client.GetAsync(other) : await client.PostAsJsonAsync(other, new { refreshToken = "x" });
        Assert.True(response.IsSuccessStatusCode, $"{other}: {response.StatusCode}");
    }

    [Fact]
    public async Task A_temporary_database_failure_is_retried()
    {
        var token = (await factory.CreateOwnerClientAsync()).DefaultRequestHeaders.Authorization;
        var failures = 0;
        using var flaky = FailingWhen(sql => sql.Contains("FROM [Employees]") && failures++ == 0 ? new TimeoutException() : null);
        var client = flaky.CreateClient();
        client.DefaultRequestHeaders.Authorization = token;

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/employees")).StatusCode);
        Assert.Equal(2, failures); // failed once, then ran again
    }

    [Fact]
    public async Task No_new_refresh_token_is_saved_when_the_old_one_cannot_be_revoked()
    {
        var refreshToken = (await factory.SignInOwnerAsync(factory.CreateClient()))["refreshToken"]!.GetValue<string>();
        using var broken = FailingWhen(sql => sql.Contains("UPDATE [RefreshTokens]") ? new InvalidOperationException("broken") : null);
        var before = await CountRefreshTokensAsync();

        var r = await broken.CreateClient().PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken });

        Assert.Equal(HttpStatusCode.InternalServerError, r.StatusCode);
        Assert.Equal(before, await CountRefreshTokensAsync());
    }

    private async Task<int> CountRefreshTokensAsync()
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().RefreshTokens.CountAsync();
    }

    /// <summary>The same API and database, but a SQL command fails when the function returns an exception for it.</summary>
    private WebApplicationFactory<Program> FailingWhen(Func<string, Exception?> failure) =>
        factory.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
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
