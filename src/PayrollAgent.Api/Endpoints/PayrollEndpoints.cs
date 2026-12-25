using PayrollAgent.Application.Dashboard;
using PayrollAgent.Application.Payroll;

namespace PayrollAgent.Api.Endpoints;

public static class PayrollEndpoints
{
    /// <summary>The pay run preview and the dashboard.</summary>
    public static RouteGroupBuilder MapPayrollEndpoints(this RouteGroupBuilder api)
    {
        api.MapPost("/payroll/preview", (PayRunPreviewRequest r, PayRunService s, CancellationToken ct) => s.PreviewAsync(r, ct))
            .WithTags("Payroll").WithSummary("Work out a month's payroll without saving it");
        api.MapGet("/dashboard", (DashboardService s, CancellationToken ct) => s.GetAsync(ct))
            .WithTags("Dashboard").WithSummary("Headcount, payroll cost, gratuity liability and records to fix");
        return api;
    }
}
