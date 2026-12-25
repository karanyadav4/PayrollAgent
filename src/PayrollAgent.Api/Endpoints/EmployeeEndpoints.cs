using PayrollAgent.Application.Employees;

namespace PayrollAgent.Api.Endpoints;

public static class EmployeeEndpoints
{
    /// <summary>Employee records, salary revisions and gratuity, under /employees.</summary>
    public static RouteGroupBuilder MapEmployeeEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/employees").WithTags("Employees");
        g.MapGet("/", (EmployeeService s, CancellationToken ct) => s.ListAsync(ct)).WithSummary("List employees");
        g.MapGet("/{id:guid}", (Guid id, EmployeeService s, CancellationToken ct) => s.GetAsync(id, ct))
            .WithSummary("Get one employee with salary history");
        g.MapPost("/", async (EmployeeRequest r, EmployeeService s, CancellationToken ct) =>
            {
                var e = await s.CreateAsync(r, ct);
                return Results.Created($"/api/v1/employees/{e.Id}", e);
            })
            .WithSummary("Add an employee with their starting salary");
        g.MapPut("/{id:guid}", (Guid id, EmployeeRequest r, EmployeeService s, CancellationToken ct) => s.UpdateAsync(id, r, ct))
            .WithSummary("Update an employee's details (not salary)");
        g.MapPost("/{id:guid}/salary", (Guid id, SalaryRequest r, EmployeeService s, CancellationToken ct) => s.ReviseSalaryAsync(id, r, ct))
            .WithSummary("Add a salary revision from a date");
        g.MapGet("/{id:guid}/gratuity", (Guid id, DateOnly? asOf, EmployeeService s, CancellationToken ct) => s.GetGratuityAsync(id, asOf, ct))
            .WithSummary("Gratuity payable and accrued on a date (default today)");
        return api;
    }
}
