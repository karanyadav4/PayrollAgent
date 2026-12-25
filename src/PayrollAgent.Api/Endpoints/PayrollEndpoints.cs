using PayrollAgent.Application.Dashboard;
using PayrollAgent.Application.Payroll;

namespace PayrollAgent.Api.Endpoints;

public static class PayrollEndpoints
{
    /// <summary>Pay runs, under /pay-runs/{year}/{month}, and the dashboard.</summary>
    public static RouteGroupBuilder MapPayrollEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/pay-runs").WithTags("Pay runs");
        g.MapGet("/", (PayRunService s, CancellationToken ct) => s.ListAsync(ct)).WithSummary("List pay runs, newest first");

        var month = g.MapGroup("/{year:int}/{month:int}");
        month.MapGet("/", (int year, int month, PayRunService s, CancellationToken ct) => s.GetAsync(new(year, month), ct))
            .WithSummary("Get a month's pay run with every payslip");
        month.MapPut("/", (int year, int month, PayRunDraftRequest r, PayRunService s, CancellationToken ct) => s.SaveDraftAsync(new(year, month), r, ct))
            .WithSummary("Create a month's draft, or replace its unpaid-leave days");
        month.MapDelete("/", async (int year, int month, PayRunService s, CancellationToken ct) =>
            {
                await s.DeleteDraftAsync(new(year, month), ct);
                return Results.NoContent();
            })
            .WithSummary("Delete a draft");
        month.MapPost("/approve", (int year, int month, ApprovePayRunRequest r, PayRunService s, CancellationToken ct) => s.ApproveAsync(new(year, month), r, ct))
            .WithSummary("Save the payslips, if the net pay is still the total you reviewed");
        month.MapPost("/reopen", (int year, int month, PayRunService s, CancellationToken ct) => s.ReopenAsync(new(year, month), ct))
            .WithSummary("Turn an approved pay run back into a draft");
        month.MapPost("/lock", (int year, int month, PayRunService s, CancellationToken ct) => s.LockAsync(new(year, month), ct))
            .WithSummary("Mark an approved pay run as paid, for good");

        api.MapGet("/dashboard", (DashboardService s, CancellationToken ct) => s.GetAsync(ct))
            .WithTags("Dashboard").WithSummary("Headcount, payroll cost, gratuity liability and records to fix");
        return api;
    }
}
