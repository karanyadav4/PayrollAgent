using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace PayrollAgent.Api.Infrastructure;

/// <summary>Requests allowed per minute, from the "RateLimits" settings.</summary>
public sealed class RateLimitOptions
{
    [Range(1, int.MaxValue)] public int AuthPerMinute { get; set; } = 10;
    [Range(1, int.MaxValue)] public int ApiPerMinute { get; set; } = 100;
}

/// <summary>
/// Counts are held in memory, so each server has its own. Behind a reverse proxy, set up forwarded headers
/// first, or every anonymous caller shares the proxy's address and so one limit.
/// </summary>
public static class RateLimits
{
    /// <summary>Strict, per IP address: slows down password guessing across many accounts.</summary>
    public const string Auth = "auth";
    /// <summary>Per signed-in user, or per IP address when there is none.</summary>
    public const string Api = "api";

    /// <summary>Registers both limits. Requests over a limit get 429 with a Retry-After header.</summary>
    public static IServiceCollection AddRateLimits(this IServiceCollection services)
    {
        services.AddOptions<RateLimitOptions>().BindConfiguration("RateLimits").ValidateDataAnnotations().ValidateOnStart();
        return services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.OnRejected = (context, _) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait))
                    context.HttpContext.Response.Headers.RetryAfter = Math.Ceiling(wait.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                return ValueTask.CompletedTask;
            };
            o.AddPolicy(Auth, http => PerMinute(IpAddress(http), Options(http).AuthPerMinute));
            o.AddPolicy(Api, http => PerMinute(http.User.FindFirstValue("sub") ?? IpAddress(http), Options(http).ApiPerMinute));
        });
    }

    /// <summary>Allows each caller a number of requests in every one-minute window, with no queueing.</summary>
    private static RateLimitPartition<string> PerMinute(string caller, int limit) =>
        RateLimitPartition.GetFixedWindowLimiter(caller, _ => new() { PermitLimit = limit, Window = TimeSpan.FromMinutes(1) });

    /// <summary>The caller's IP address.</summary>
    private static string IpAddress(HttpContext http) => http.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    /// <summary>The current limits.</summary>
    private static RateLimitOptions Options(HttpContext http) =>
        http.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;
}
