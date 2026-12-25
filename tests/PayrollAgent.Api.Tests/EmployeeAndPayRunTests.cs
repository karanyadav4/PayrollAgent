using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace PayrollAgent.Api.Tests;

/// <summary>Employee validation, and the parts of a pay run that depend on earlier months.</summary>
public class EmployeeAndPayRunTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static async Task<string> AddAsync(HttpClient client, JsonObject employee) =>
        (await (await client.PostAsJsonAsync("/api/v1/employees", employee)).JsonAsync(HttpStatusCode.Created))["id"]!.GetValue<string>();

    private static async Task<JsonNode> PayslipAsync(HttpClient client, string id, int year, int month)
    {
        var run = await (await client.PostAsJsonAsync("/api/v1/payroll/preview", new { year, month })).JsonAsync(HttpStatusCode.OK);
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
        var r = await client.PostAsJsonAsync("/api/v1/employees", TestData.Employee(new { basic = 30000 }, "LONG", (field, tooLong)));
        var errors = (await r.JsonAsync(HttpStatusCode.BadRequest))["errors"]!.AsObject();
        Assert.Equal(field, Assert.Single(errors).Key, ignoreCase: true);
    }

    [Fact]
    public async Task ESI_continues_after_a_raise_until_the_contribution_period_ends()
    {
        var client = await factory.CreateOwnerClientAsync();
        var id = await AddAsync(client, TestData.Employee(new { basic = 20000 }, "ESI"));
        await (await client.PostAsJsonAsync($"/api/v1/employees/{id}/salary", new { effectiveFrom = "2026-07-01", basic = 24000 })).JsonAsync(HttpStatusCode.OK);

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

    [Fact]
    public async Task Pay_run_splits_the_month_when_a_raise_starts_part_way_through()
    {
        // 15 days at 1,000 + 16 days at 2,000; the raise after the exit date is ignored
        var client = await factory.CreateOwnerClientAsync();
        var id = await AddAsync(client, TestData.Employee(new { basic = 31000 }, "RAISE", ("dateOfExit", "2027-01-10")));
        foreach (var (effectiveFrom, basic) in new[] { ("2026-12-16", 62000), ("2027-01-15", 93000) })
            await (await client.PostAsJsonAsync($"/api/v1/employees/{id}/salary", new { effectiveFrom, basic })).JsonAsync(HttpStatusCode.OK);

        Assert.Equal(47000m, (await PayslipAsync(client, id, 2026, 12))["gross"]!.GetValue<decimal>());
        Assert.Equal(20000m, (await PayslipAsync(client, id, 2027, 1))["gross"]!.GetValue<decimal>());
    }

    [Theory]
    [InlineData(2026, 3, HttpStatusCode.BadRequest)]
    [InlineData(2026, 4, HttpStatusCode.OK)]
    [InlineData(2027, 3, HttpStatusCode.OK)]
    [InlineData(2027, 4, HttpStatusCode.BadRequest)]
    [InlineData(2026, 13, HttpStatusCode.BadRequest)]
    public async Task Pay_runs_are_refused_outside_the_financial_year_the_rules_cover(int year, int month, HttpStatusCode expected)
    {
        var client = await factory.CreateOwnerClientAsync();
        await (await client.PostAsJsonAsync("/api/v1/payroll/preview", new { year, month })).JsonAsync(expected);
    }
}
