using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using PayrollAgent.Api.Endpoints;
using PayrollAgent.Api.Infrastructure;
using PayrollAgent.Application;
using PayrollAgent.Infrastructure;
using PayrollAgent.Infrastructure.Persistence;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddRateLimits();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ExceptionHandler>();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi(o => o.AddDocumentTransformer<BearerSecuritySchemeTransformer>());

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();                                  // /openapi/v1.json
    app.MapScalarApiReference(o => o.WithTitle("PayrollAgent API")); // /scalar
    // Swagger UI at /swagger, reading the same built-in OpenAPI document.
    // Click "Authorize", paste the accessToken from /api/v1/auth/login, and every call sends it.
    app.UseSwaggerUI(o =>
    {
        o.SwaggerEndpoint("/openapi/v1.json", "PayrollAgent API v1");
        o.DocumentTitle = "PayrollAgent API";
        o.EnablePersistAuthorization(); // keep the token after a page refresh
        o.EnableTryItOutByDefault();
        o.DisplayRequestDuration();
    });
    if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        try
        {
            await db.Database.MigrateAsync();
        }
        catch (Exception ex) when (ex is Microsoft.Data.SqlClient.SqlException or Microsoft.EntityFrameworkCore.Storage.RetryLimitExceededException)
        {
            var target = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(db.Database.GetConnectionString());
            app.Logger.LogCritical(ex,
                "Could not create or update database '{Database}' on SQL Server '{Server}'. " +
                "Check that SQL Server is running and that ConnectionStrings:Default in appsettings.Development.json " +
                "points at it (for LocalDB use Server=(localdb)\\MSSQLLocalDB; for SQL Express use Server=localhost\\SQLEXPRESS).",
                target.InitialCatalog, target.DataSource);
            throw;
        }
    }
}

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseRateLimiter(); // after authentication, so requests can be counted per user
app.UseAuthorization();

var api = app.MapGroup("/api/v1").RequireAuthorization().RequireRateLimiting(RateLimits.Api);
api.MapAuthEndpoints();
api.MapBusinessEndpoints();
api.MapEmployeeEndpoints();
api.MapPayrollEndpoints();

app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();

app.Run();

/// <summary>Exposed so integration tests can start the app with WebApplicationFactory.</summary>
public partial class Program;
