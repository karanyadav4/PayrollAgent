using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace PayrollAgent.Api.Tests;

/// <summary>Employee validation, and the parts of a pay run that depend on earlier months.</summary>
public class EmployeeAndPayRunTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static async Task<string> AddAsync(HttpClient client, JsonObject employee) =>
        (await (await client.PostAsJsonAsync("/api/employees", employee)).JsonAsync(HttpStatusCode.Created))["id"]!.GetValue<string>();

    private static async Task<JsonNode> PayslipAsync(HttpClient client, string id, int year, int month)
    {
        var run = await (await client.PostAsJsonAsync("/api/payroll/preview", new { year, month })).JsonAsync(HttpStatusCode.OK);
        return run["lines"]!.AsArray().Single(l => l!["employeeId"]!.GetValue<string>() == id)!["payslip"]!;
    }

    [Theory]
    [InlineData("email")]
    [InlineData("addressLine2")]
    [InlineData("department")]
    [InlineData("fatherOrSpouseName")]
    [InlineData("emergencyContact")]
    [InlineData("bankAccountName")]
    [InlineData("bankName")]
    public async Task Text_too_long_for_its_column_is_a_validation_error(string field)
    {
        var client = await factory.CreateOwnerClientAsync();
        var tooLong = new string('a', 300) + "@example.com";
        var r = await client.PostAsJsonAsync("/api/employees", TestData.Employee(new { basic = 30000 }, "LONG", (field, tooLong)));
        var errors = (await r.JsonAsync(HttpStatusCode.BadRequest))["errors"]!.AsObject();
        Assert.Equal(field, Assert.Single(errors).Key, ignoreCase: true);
    }

    [Fact]
    public async Task ESI_continues_after_a_raise_until_the_contribution_period_ends()
    {
        var client = await factory.CreateOwnerClientAsync();
        var id = await AddAsync(client, TestData.Employee(new { basic = 20000 }, "ESI"));
        await (await client.PostAsJsonAsync($"/api/employees/{id}/salary", new { effectiveFrom = "2026-07-01", basic = 24000 })).JsonAsync(HttpStatusCode.OK);

        Assert.True((await PayslipAsync(client, id, 2026, 9))["esiCovered"]!.GetValue<bool>());
        Assert.False((await PayslipAsync(client, id, 2026, 10))["esiCovered"]!.GetValue<bool>());
    }

    [Fact]
    public async Task TDS_for_a_leaver_adds_up_to_the_whole_years_tax()
    {
        // 2,00,000 a month April to December: 18L, taxable 17.25L, tax 1,50,800 spread evenly over nine months
        var client = await factory.CreateOwnerClientAsync();
        var id = await AddAsync(client, TestData.Employee(new { basic = 200000 }, "EXIT", ("dateOfExit", "2026-12-31")));

        decimal total = 0;
        foreach (var month in Enumerable.Range(4, 9))
            total += (await PayslipAsync(client, id, 2026, month))["deductions"]!["tds"]!.GetValue<decimal>();
        Assert.Equal(150800m, total);
    }
}
