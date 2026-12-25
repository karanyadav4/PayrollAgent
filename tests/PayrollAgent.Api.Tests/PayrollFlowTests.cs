using System.Net;
using System.Net.Http.Json;

namespace PayrollAgent.Api.Tests;

/// <summary>
/// Drives the API end to end the way a client would: register, set up the business,
/// add an employee, revise salary, then check gratuity, the pay run and the dashboard.
/// Expected rupee amounts were worked out by hand (see the Domain tests for the breakdown).
/// </summary>
public class PayrollFlowTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Full_flow_from_registration_to_pay_run()
    {
        var client = factory.CreateClient();

        // Anything under /api needs a token
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/employees")).StatusCode);

        // The first person registers and becomes the owner; registration then closes
        var tokens = await factory.SignInOwnerAsync(client);
        var second = await client.PostAsJsonAsync("/api/v1/auth/register", new { fullName = "Someone", email = "x@example.com", password = "a-long-passphrase" });
        Assert.Equal(HttpStatusCode.Forbidden, second.StatusCode);

        client.UseToken(tokens);
        var me = await (await client.GetAsync("/api/v1/auth/me")).JsonAsync(HttpStatusCode.OK);
        Assert.Equal("Owner", me["roles"]![0]!.GetValue<string>());

        // Employees need a business first
        Assert.Equal(HttpStatusCode.Conflict, (await client.GetAsync("/api/v1/employees")).StatusCode);

        // Bad business data is rejected field by field
        var bad = await client.PostAsJsonAsync("/api/v1/business", new { name = "", legalName = "x", constitution = "Llp", pan = "bad", addressLine1 = "12 MG Road", city = "Pune", state = "ZZ", pincode = "11", email = "no", phone = "1" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var errors = (await bad.JsonAsync())["errors"]!.AsObject();
        Assert.True(errors.ContainsKey("Pan") && errors.ContainsKey("State") && errors.ContainsKey("Pincode"));

        var biz = await client.PostAsJsonAsync("/api/v1/business", TestData.Business());
        Assert.Equal(HttpStatusCode.Created, biz.StatusCode);
        Assert.Equal("ABCDE1234F", (await biz.JsonAsync())["pan"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/v1/business", TestData.Business())).StatusCode);

        // An employee needs a salary when added
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/employees", TestData.Employee(null))).StatusCode);

        // Starting salary 50,000 from joining (basic 15,000, HRA 20,000, special 15,000)
        var created = await client.PostAsJsonAsync("/api/v1/employees", TestData.Employee(new { basic = 15000, hra = 20000, specialAllowance = 15000 }));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var asha = await created.JsonAsync();
        var id = asha["id"]!.GetValue<string>();
        Assert.Equal(25000m, asha["currentSalary"]!["wagesForPfAndGratuity"]!.GetValue<decimal>()); // 50% rule
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/v1/employees", TestData.Employee(new { basic = 1000 }))).StatusCode);

        // Raise to 60,000 from 1 Dec 2026; history is kept
        var raised = await (await client.PostAsJsonAsync($"/api/v1/employees/{id}/salary", new { effectiveFrom = "2026-12-01", basic = 25000, hra = 20000, specialAllowance = 15000 })).JsonAsync(HttpStatusCode.OK);
        Assert.Equal(2, raised["salaryHistory"]!.AsArray().Count);
        Assert.Equal(60000m, raised["currentSalary"]!["gross"]!.GetValue<decimal>());

        // Salary can't be changed through the details endpoint
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/v1/employees/{id}", TestData.Employee(new { basic = 1 }))).StatusCode);

        // Gratuity on 21 Dec 2026: 7 years 3 months → 7 years × 15/26 × 30,000 = 1,21,153.85
        var g = await (await client.GetAsync($"/api/v1/employees/{id}/gratuity")).JsonAsync(HttpStatusCode.OK);
        Assert.True(g["eligible"]!.GetValue<bool>());
        Assert.Equal(7, g["countedYears"]!.GetValue<int>());
        Assert.Equal(121153.85m, g["amountPayable"]!.GetValue<decimal>());

        // December 2026 pay run: Apr–Nov at 50,000 so TDS projection is 6,40,000 → taxable 5,65,000 → no tax
        var run = await (await client.PostAsJsonAsync("/api/v1/payroll/preview", new { year = 2026, month = 12 })).JsonAsync(HttpStatusCode.OK);
        var slip = run["lines"]![0]!["payslip"]!;
        Assert.Equal(60000m, slip["gross"]!.GetValue<decimal>());
        Assert.Equal(3000m, slip["deductions"]!["pf"]!.GetValue<decimal>());
        Assert.Equal(200m, slip["deductions"]!["professionalTax"]!.GetValue<decimal>());
        Assert.Equal(565000m, slip["tds"]!["taxableIncome"]!.GetValue<decimal>());
        Assert.Equal(56800m, slip["netPay"]!.GetValue<decimal>());
        Assert.Equal(63250m, run["totals"]!["totalCost"]!.GetValue<decimal>());

        // Loss-of-pay days are applied per employee
        var lop = await (await client.PostAsJsonAsync("/api/v1/payroll/preview", new { year = 2026, month = 12, lopDays = new Dictionary<string, decimal> { [id] = 2 } })).JsonAsync(HttpStatusCode.OK);
        Assert.Equal(29m, lop["lines"]![0]!["payslip"]!["payableDays"]!.GetValue<decimal>());

        // Dashboard
        var dash = await (await client.GetAsync("/api/v1/dashboard")).JsonAsync(HttpStatusCode.OK);
        Assert.Equal("2026-12-21", dash["today"]!.GetValue<string>()); // the date in India, not in UTC
        Assert.Equal(1, dash["activeEmployees"]!.GetValue<int>());
        Assert.Equal(60000m, dash["monthlyGrossPayroll"]!.GetValue<decimal>());
        Assert.Equal(121153.85m, dash["gratuityLiability"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task Refresh_tokens_rotate_and_a_reused_token_is_refused()
    {
        var client = factory.CreateClient();
        var first = (await factory.SignInOwnerAsync(client))["refreshToken"]!.GetValue<string>();

        var rotated = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = first });
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        var next = (await rotated.JsonAsync())["refreshToken"]!.GetValue<string>();

        // Using the old token again looks like theft: it fails and the new one is revoked too
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = first })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = next })).StatusCode);

        // Wrong password
        var wrong = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "owner@example.com", password = "not-the-password" });
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
    }
}
