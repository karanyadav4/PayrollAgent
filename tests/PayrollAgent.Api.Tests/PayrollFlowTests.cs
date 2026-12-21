using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace PayrollAgent.Api.Tests;

/// <summary>
/// Drives the API end to end the way a client would: register, set up the business,
/// add an employee, revise salary, then check gratuity, the pay run and the dashboard.
/// Expected rupee amounts were worked out by hand (see the Domain tests for the breakdown).
/// </summary>
public class PayrollFlowTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static object Business(string name = "Chai Point") => new
    {
        name, legalName = "Chai Point Foods LLP", constitution = "Llp", pan = "abcde1234f",
        addressLine1 = "12 MG Road", city = "Pune", state = "MH", pincode = "411001",
        email = "hr@chai.example", phone = "9876543210",
    };

    private static object Asha(object? salary) => new
    {
        employeeCode = "E001", firstName = "Asha", lastName = "Patil", dateOfBirth = "1992-05-10", gender = "Female",
        phone = "9123456780", addressLine1 = "4 FC Road", city = "Pune", state = "MH", pincode = "411004",
        designation = "Barista", employmentType = "Permanent", dateOfJoining = "2019-09-01", workState = "MH",
        pan = "PQRSX1234K", uan = "100200300400", taxRegime = "New", pfOptedOut = false,
        bankAccountNumber = "123456789012", bankIfsc = "hdfc0001234", salary,
    };

    private static readonly SemaphoreSlim OwnerLock = new(1, 1);

    /// <summary>Registers the owner the first time it is called, and logs in after that.</summary>
    private static async Task<JsonNode> SignInOwnerAsync(HttpClient client)
    {
        await OwnerLock.WaitAsync();
        try
        {
            var login = await client.PostAsJsonAsync("/api/auth/login", new { email = "owner@example.com", password = "a-long-passphrase" });
            if (login.StatusCode == HttpStatusCode.OK) return await Body(login);
            var reg = await client.PostAsJsonAsync("/api/auth/register", new { fullName = "Karan Owner", email = "owner@example.com", password = "a-long-passphrase" });
            Assert.Equal(HttpStatusCode.OK, reg.StatusCode);
            return await Body(reg);
        }
        finally { OwnerLock.Release(); }
    }

    private static async Task<JsonNode> Body(HttpResponseMessage r) => JsonNode.Parse(await r.Content.ReadAsStringAsync())!;

    [Fact]
    public async Task Full_flow_from_registration_to_pay_run()
    {
        var client = factory.CreateClient();

        // Anything under /api needs a token
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/employees")).StatusCode);

        // The first person registers and becomes the owner; registration then closes
        var tokens = await SignInOwnerAsync(client);
        var second = await client.PostAsJsonAsync("/api/auth/register", new { fullName = "Someone", email = "x@example.com", password = "a-long-passphrase" });
        Assert.Equal(HttpStatusCode.Forbidden, second.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens["accessToken"]!.GetValue<string>());
        var meResponse = await client.GetAsync("/api/auth/me");
        Assert.True(meResponse.IsSuccessStatusCode, await meResponse.Content.ReadAsStringAsync());
        var me = await Body(meResponse);
        Assert.Equal("Owner", me["roles"]![0]!.GetValue<string>());

        // Employees need a business first
        Assert.Equal(HttpStatusCode.Conflict, (await client.GetAsync("/api/employees")).StatusCode);

        // Bad business data is rejected field by field
        var bad = await client.PostAsJsonAsync("/api/business", new { name = "", legalName = "x", constitution = "Llp", pan = "bad", addressLine1 = "12 MG Road", city = "Pune", state = "ZZ", pincode = "11", email = "no", phone = "1" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var errors = (await Body(bad))["errors"]!.AsObject();
        Assert.True(errors.ContainsKey("Pan") && errors.ContainsKey("State") && errors.ContainsKey("Pincode"));

        var biz = await client.PostAsJsonAsync("/api/business", Business());
        Assert.Equal(HttpStatusCode.Created, biz.StatusCode);
        Assert.Equal("ABCDE1234F", (await Body(biz))["pan"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/business", Business())).StatusCode);

        // An employee needs a salary when added
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/employees", Asha(null))).StatusCode);

        // Starting salary 50,000 from joining (basic 15,000, HRA 20,000, special 15,000)
        var created = await client.PostAsJsonAsync("/api/employees", Asha(new { basic = 15000, hra = 20000, specialAllowance = 15000 }));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var asha = await Body(created);
        var id = asha["id"]!.GetValue<string>();
        Assert.Equal(25000m, asha["currentSalary"]!["wagesForPfAndGratuity"]!.GetValue<decimal>()); // 50% rule
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/employees", Asha(new { basic = 1000 }))).StatusCode);

        // Raise to 60,000 from 1 Dec 2026; history is kept
        var raised = await Body(await client.PostAsJsonAsync($"/api/employees/{id}/salary", new { effectiveFrom = "2026-12-01", basic = 25000, hra = 20000, specialAllowance = 15000 }));
        Assert.Equal(2, raised["salaryHistory"]!.AsArray().Count);
        Assert.Equal(60000m, raised["currentSalary"]!["gross"]!.GetValue<decimal>());

        // Salary can't be changed through the details endpoint
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/employees/{id}", Asha(new { basic = 1 }))).StatusCode);

        // Gratuity on 21 Dec 2026: 7 years 3 months → 7 years × 15/26 × 30,000 = 1,21,153.85
        var g = await Body(await client.GetAsync($"/api/employees/{id}/gratuity"));
        Assert.True(g["eligible"]!.GetValue<bool>());
        Assert.Equal(7, g["countedYears"]!.GetValue<int>());
        Assert.Equal(121153.85m, g["amountPayable"]!.GetValue<decimal>());

        // December 2026 pay run: Apr–Nov at 50,000 so TDS projection is 6,40,000 → taxable 5,65,000 → no tax
        var run = await Body(await client.PostAsJsonAsync("/api/payroll/preview", new { year = 2026, month = 12 }));
        var slip = run["lines"]![0]!["payslip"]!;
        Assert.Equal(60000m, slip["gross"]!.GetValue<decimal>());
        Assert.Equal(3000m, slip["deductions"]!["pf"]!.GetValue<decimal>());
        Assert.Equal(200m, slip["deductions"]!["professionalTax"]!.GetValue<decimal>());
        Assert.Equal(565000m, slip["tds"]!["taxableIncome"]!.GetValue<decimal>());
        Assert.Equal(56800m, slip["netPay"]!.GetValue<decimal>());
        Assert.Equal(63250m, run["totals"]!["totalCost"]!.GetValue<decimal>());

        // Loss-of-pay days are applied per employee
        var lop = await Body(await client.PostAsJsonAsync("/api/payroll/preview", new { year = 2026, month = 12, lopDays = new Dictionary<string, decimal> { [id] = 2 } }));
        Assert.Equal(29m, lop["lines"]![0]!["payslip"]!["payableDays"]!.GetValue<decimal>());

        // Dashboard
        var dash = await Body(await client.GetAsync("/api/dashboard"));
        Assert.Equal(1, dash["activeEmployees"]!.GetValue<int>());
        Assert.Equal(60000m, dash["monthlyGrossPayroll"]!.GetValue<decimal>());
        Assert.Equal(121153.85m, dash["gratuityLiability"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task Refresh_tokens_rotate_and_a_reused_token_is_refused()
    {
        var client = factory.CreateClient();
        var first = (await SignInOwnerAsync(client))["refreshToken"]!.GetValue<string>();

        var rotated = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = first });
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        var next = (await Body(rotated))["refreshToken"]!.GetValue<string>();

        // Using the old token again looks like theft: it fails and the new one is revoked too
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = first })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = next })).StatusCode);

        // Wrong password
        var wrong = await client.PostAsJsonAsync("/api/auth/login", new { email = "owner@example.com", password = "not-the-password" });
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
    }
}
