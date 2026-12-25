using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace PayrollAgent.Api.Tests;

/// <summary>
/// Saved pay runs. Approving a month affects the whole business, so every test gets its own database.
/// The one employee, Asha, earns 2,00,000 basic a month and works in Maharashtra.
/// </summary>
public sealed class PayRunTests : IAsyncLifetime
{
    private readonly ApiFactory _factory = new();
    private HttpClient _client = null!;
    private string _asha = null!;

    public async Task InitializeAsync()
    {
        await _factory.InitializeAsync();
        _client = await _factory.CreateOwnerClientAsync();
        _asha = await AddEmployeeAsync("E001");
    }

    public Task DisposeAsync() => ((IAsyncLifetime)_factory).DisposeAsync();

    [Fact]
    public async Task Moves_from_draft_to_approved_to_locked_and_each_step_can_be_repeated()
    {
        var draft = await PutAsync(12);
        Assert.Equal("Draft", Status(draft));
        await ExpectAsync(HttpStatusCode.Conflict, 12, "lock"); // not approved yet

        var approved = await ApproveAsync(12);
        Assert.Equal("Approved", Status(approved));
        Assert.True(JsonNode.DeepEquals(draft["lines"], approved["lines"]), $"Draft:\n{draft}\nSaved:\n{approved}");
        Assert.Equal("Approved", Status(await ApproveAsync(12)));
        await PutAsync(12, HttpStatusCode.Conflict);

        Assert.Equal("Draft", Status(await ExpectAsync(HttpStatusCode.OK, 12, "reopen")));
        Assert.Equal("Draft", Status(await ExpectAsync(HttpStatusCode.OK, 12, "reopen")));
        await ApproveAsync(12);

        Assert.Equal("Locked", Status(await ExpectAsync(HttpStatusCode.OK, 12, "lock")));
        Assert.Equal("Locked", Status(await ExpectAsync(HttpStatusCode.OK, 12, "lock")));
        await ExpectAsync(HttpStatusCode.Conflict, 12, "reopen");
        Assert.Equal(HttpStatusCode.Conflict, (await _client.DeleteAsync(Url(12))).StatusCode);

        var listed = Assert.Single((await (await _client.GetAsync("/api/v1/pay-runs")).JsonAsync(HttpStatusCode.OK)).AsArray())!;
        Assert.Equal("Locked", Status(listed));
        Assert.Equal(NetPay(draft), listed["netPay"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task A_draft_can_be_deleted_more_than_once()
    {
        await PutAsync(12);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync(Url(12))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync(Url(12))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(Url(12))).StatusCode);
    }

    [Fact]
    public async Task Later_tax_uses_the_unpaid_leave_saved_in_an_approved_month()
    {
        // November: 15 of 30 days, so 1,00,000. Year: 7 × 2L (April to October, estimated) + 1L + 4 × 2L = 23L.
        // Taxable 22.25L: 20k + 40k + 60k + 80k + 56,250 = 2,56,250; + 4% = 2,66,500.
        // April to October deduct 24,375 each = 1,70,625. The other 95,875 over five months = 19,175 each.
        await PutAsync(11, lopDays: 15);
        await ApproveAsync(11);
        var december = await PutAsync(12);

        var tds = Payslip(december)["tds"]!;
        Assert.Equal(2300000m, tds["projectedAnnualGross"]!.GetValue<decimal>());
        Assert.Equal(19175m, tds["monthlyTds"]!.GetValue<decimal>());
        Assert.Contains(december["notes"]!.AsArray(), n => n!.GetValue<string>().Contains("Apr 2026") && !n.GetValue<string>().Contains("Nov 2026"));
    }

    [Fact]
    public async Task An_approved_payslip_does_not_change_when_the_employee_does()
    {
        await PutAsync(12);
        await ApproveAsync(12);

        var renamed = TestData.Employee(null, "E001", ("lastName", "Kulkarni"));
        await (await _client.PutAsJsonAsync($"/api/v1/employees/{_asha}", renamed)).JsonAsync(HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.Conflict, (await ReviseSalaryAsync("2026-12-31")).StatusCode); // would never be paid
        Assert.Equal(HttpStatusCode.OK, (await ReviseSalaryAsync("2027-01-01")).StatusCode);

        var saved = await (await _client.GetAsync(Url(12))).JsonAsync(HttpStatusCode.OK);
        Assert.Equal("Asha Patil", saved["lines"]![0]!["employeeName"]!.GetValue<string>());
        Assert.Equal(200000m, Payslip(saved)["gross"]!.GetValue<decimal>());
    }

    [Theory] // Asha joined on 2019-09-01 and has not left. Only December 2026 is approved, for the full month.
    [InlineData("dateOfExit", "2026-12-10", HttpStatusCode.Conflict)]
    [InlineData("dateOfExit", "2026-11-30", HttpStatusCode.Conflict)]
    [InlineData("dateOfJoining", "2026-12-02", HttpStatusCode.Conflict)]
    [InlineData("dateOfExit", "2026-12-31", HttpStatusCode.OK)] // still employed all month
    [InlineData("dateOfExit", "2027-01-15", HttpStatusCode.OK)]
    [InlineData("dateOfJoining", "2018-09-01", HttpStatusCode.OK)]
    public async Task Dates_that_change_the_days_paid_in_an_approved_month_are_refused(string field, string date, HttpStatusCode expected)
    {
        await PutAsync(12);
        await ApproveAsync(12);
        var response = await _client.PutAsJsonAsync($"/api/v1/employees/{_asha}", TestData.Employee(null, "E001", (field, date)));
        var body = await response.JsonAsync(expected);
        if (expected == HttpStatusCode.Conflict) Assert.Contains("2026-12", body["title"]!.GetValue<string>());
    }

    [Fact]
    public async Task Months_are_approved_in_order()
    {
        await PutAsync(11);
        await PutAsync(12);
        await ExpectAsync(HttpStatusCode.Conflict, 12, "approve", new { netPay = NetPay(await PutAsync(12)) }); // November is a draft

        await ApproveAsync(11);
        await ApproveAsync(12);
        await ExpectAsync(HttpStatusCode.Conflict, 11, "reopen"); // December was built on it
        await PutAsync(10, HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Approval_is_refused_when_the_total_is_not_the_one_reviewed()
    {
        var reviewed = NetPay(await PutAsync(12));
        await AddEmployeeAsync("E002");
        await ExpectAsync(HttpStatusCode.Conflict, 12, "approve", new { netPay = reviewed });
    }

    [Fact]
    public async Task Approval_is_refused_while_there_are_blockers()
    {
        await AddEmployeeAsync("OLD", ("taxRegime", "Old"));
        var draft = await PutAsync(12);
        var problem = await ExpectAsync(HttpStatusCode.Conflict, 12, "approve", new { netPay = NetPay(draft) });
        Assert.Contains("Old tax regime", problem["title"]!.GetValue<string>());
    }

    [Fact]
    public async Task Approving_at_the_same_moment_saves_one_set_of_payslips()
    {
        var netPay = NetPay(await PutAsync(12));
        // Three, because one wins each round, so the slowest needs two of the three retries.
        var responses = await Task.WhenAll(Enumerable.Range(0, 3)
            .Select(_ => _client.PostAsJsonAsync($"{Url(12)}/approve", new { netPay })));

        foreach (var r in responses) await r.JsonAsync(HttpStatusCode.OK);
        var saved = await (await _client.GetAsync(Url(12))).JsonAsync(HttpStatusCode.OK);
        Assert.Single(saved["lines"]!.AsArray());
    }

    [Fact]
    public async Task A_month_cannot_be_reopened_while_the_next_one_is_being_approved()
    {
        await PutAsync(11);
        await ApproveAsync(11);
        var netPay = NetPay(await PutAsync(12));

        var responses = await Task.WhenAll(
            _client.PostAsJsonAsync($"{Url(12)}/approve", new { netPay }),
            _client.PostAsJsonAsync($"{Url(11)}/reopen", new { }));

        // Whichever is first wins, and the other is refused by the rule it would break.
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], responses.Select(r => r.StatusCode).Order());
    }

    [Fact]
    public async Task Approval_is_retried_from_a_clean_start_after_a_temporary_failure()
    {
        var netPay = NetPay(await PutAsync(12));
        var failures = 0;
        using var flaky = _factory.FailingWhen(sql => sql.Contains("[PayRunLines]") && sql.Contains("INSERT") && failures++ == 0 ? new TimeoutException() : null);
        var client = flaky.CreateClient();
        client.DefaultRequestHeaders.Authorization = _client.DefaultRequestHeaders.Authorization;

        var approved = await (await client.PostAsJsonAsync($"{Url(12)}/approve", new { netPay })).JsonAsync(HttpStatusCode.OK);
        Assert.Equal(2, failures);
        Assert.Single(approved["lines"]!.AsArray());
    }

    private static string Url(int month) => $"/api/v1/pay-runs/2026/{month}";
    private static string Status(JsonNode run) => run["status"]!.GetValue<string>();
    private static decimal NetPay(JsonNode run) => run["totals"]!["netPay"]!.GetValue<decimal>();
    private static JsonNode Payslip(JsonNode run) => run["lines"]![0]!["payslip"]!;

    private async Task<string> AddEmployeeAsync(string code, params (string Field, JsonNode? Value)[] changes) =>
        (await (await _client.PostAsJsonAsync("/api/v1/employees", TestData.Employee(new { basic = 200000 }, code, changes)))
            .JsonAsync(HttpStatusCode.Created))["id"]!.GetValue<string>();

    private Task<HttpResponseMessage> ReviseSalaryAsync(string effectiveFrom) =>
        _client.PostAsJsonAsync($"/api/v1/employees/{_asha}/salary", new { effectiveFrom, basic = 300000 });

    private async Task<JsonNode> PutAsync(int month, HttpStatusCode expected = HttpStatusCode.OK, decimal lopDays = 0) =>
        await (await _client.PutAsJsonAsync(Url(month), new { lopDays = new Dictionary<string, decimal> { [_asha] = lopDays } })).JsonAsync(expected);

    /// <summary>Approves the net pay that the pay run shows now.</summary>
    private async Task<JsonNode> ApproveAsync(int month)
    {
        var current = await (await _client.GetAsync(Url(month))).JsonAsync(HttpStatusCode.OK);
        return await ExpectAsync(HttpStatusCode.OK, month, "approve", new { netPay = NetPay(current) });
    }

    private async Task<JsonNode> ExpectAsync(HttpStatusCode expected, int month, string action, object? body = null) =>
        await (await _client.PostAsJsonAsync($"{Url(month)}/{action}", body ?? new { })).JsonAsync(expected);
}
