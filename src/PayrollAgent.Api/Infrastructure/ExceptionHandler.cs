using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using PayrollAgent.Application.Common;
using PayrollAgent.Infrastructure.Auth;

namespace PayrollAgent.Api.Infrastructure;

/// <summary>Turns known exceptions into RFC 9457 problem responses, so every error has the same shape.</summary>
public sealed class ExceptionHandler(IProblemDetailsService problems, ILogger<ExceptionHandler> logger) : IExceptionHandler
{
    /// <summary>Writes the problem response. Only unexpected errors are logged, and their details are not sent to the caller.</summary>
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception ex, CancellationToken ct)
    {
        ProblemDetails details = ex switch
        {
            ValidationException v => new HttpValidationProblemDetails(
                v.Errors.GroupBy(e => e.PropertyName).ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray()))
            { Status = 400, Title = "Some fields are invalid." },
            NotFoundException => new() { Status = 404, Title = ex.Message },
            ConflictException => new() { Status = 409, Title = ex.Message },
            BusinessNotSetUpException => new() { Status = 409, Title = ex.Message },
            ForbiddenException => new() { Status = 403, Title = ex.Message },
            UnauthorizedException => new() { Status = 401, Title = ex.Message },
            BadHttpRequestException b => new() { Status = 400, Title = "The request body could not be read.", Detail = b.Message },
            _ => new() { Status = 500, Title = "Something went wrong on the server." },
        };
        if (details.Status == 500) logger.LogError(ex, "Unhandled exception");

        http.Response.StatusCode = details.Status!.Value;
        return await problems.TryWriteAsync(new() { HttpContext = http, ProblemDetails = details, Exception = ex });
    }
}
