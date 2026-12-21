using PayrollAgent.Application.Businesses;

namespace PayrollAgent.Api.Endpoints;

public static class BusinessEndpoints
{
    public static RouteGroupBuilder MapBusinessEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/business").WithTags("Business");
        g.MapGet("/", (BusinessService s, CancellationToken ct) => s.GetAsync(ct)).WithSummary("Get the business profile");
        g.MapPost("/", async (BusinessRequest r, BusinessService s, CancellationToken ct) =>
                Results.Created("/api/business", await s.CreateAsync(r, ct)))
            .WithSummary("Set up the business profile (once)");
        g.MapPut("/", (BusinessRequest r, BusinessService s, CancellationToken ct) => s.UpdateAsync(r, ct))
            .WithSummary("Update the business profile");
        return api;
    }
}
