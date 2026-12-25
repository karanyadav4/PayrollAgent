namespace PayrollAgent.Domain;

/// <summary>Indian states and union territories, keyed by ISO 3166-2:IN code.</summary>
public static class IndianStates
{
    public static readonly IReadOnlyDictionary<string, string> All = new Dictionary<string, string>
    {
        ["AN"] = "Andaman and Nicobar Islands", ["AP"] = "Andhra Pradesh", ["AR"] = "Arunachal Pradesh",
        ["AS"] = "Assam", ["BR"] = "Bihar", ["CH"] = "Chandigarh", ["CT"] = "Chhattisgarh",
        ["DH"] = "Dadra and Nagar Haveli and Daman and Diu", ["DL"] = "Delhi", ["GA"] = "Goa",
        ["GJ"] = "Gujarat", ["HR"] = "Haryana", ["HP"] = "Himachal Pradesh", ["JK"] = "Jammu and Kashmir",
        ["JH"] = "Jharkhand", ["KA"] = "Karnataka", ["KL"] = "Kerala", ["LA"] = "Ladakh", ["LD"] = "Lakshadweep",
        ["MP"] = "Madhya Pradesh", ["MH"] = "Maharashtra", ["MN"] = "Manipur", ["ML"] = "Meghalaya",
        ["MZ"] = "Mizoram", ["NL"] = "Nagaland", ["OR"] = "Odisha", ["PY"] = "Puducherry", ["PB"] = "Punjab",
        ["RJ"] = "Rajasthan", ["SK"] = "Sikkim", ["TN"] = "Tamil Nadu", ["TG"] = "Telangana", ["TR"] = "Tripura",
        ["UP"] = "Uttar Pradesh", ["UT"] = "Uttarakhand", ["WB"] = "West Bengal",
    };

    /// <summary>True for a known code in upper case.</summary>
    public static bool IsValid(string? code) => code is not null && All.ContainsKey(code);
}
