using System.Text.Json;
using System.Text.Json.Nodes;

namespace PayrollAgent.Api.Tests;

internal static class TestData
{
    public static object Business() => new
    {
        name = "Chai Point", legalName = "Chai Point Foods LLP", constitution = "Llp", pan = "abcde1234f",
        addressLine1 = "12 MG Road", city = "Pune", state = "MH", pincode = "411001",
        email = "hr@chai.example", phone = "9876543210",
    };

    /// <summary>A valid employee request. Pass extra fields to add to it or replace what is there.</summary>
    public static JsonObject Employee(object? salary, string code = "E001", params (string Field, JsonNode? Value)[] changes)
    {
        var e = JsonSerializer.SerializeToNode(new
        {
            employeeCode = code, firstName = "Asha", lastName = "Patil", dateOfBirth = "1992-05-10", gender = "Female",
            phone = "9123456780", addressLine1 = "4 FC Road", city = "Pune", state = "MH", pincode = "411004",
            designation = "Barista", employmentType = "Permanent", dateOfJoining = "2019-09-01", workState = "MH",
            pan = "PQRSX1234K", uan = "100200300400", taxRegime = "New", pfOptedOut = false,
            bankAccountNumber = "123456789012", bankIfsc = "hdfc0001234", salary,
        })!.AsObject();
        foreach (var (field, value) in changes) e[field] = value;
        return e;
    }
}
