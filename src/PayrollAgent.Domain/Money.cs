namespace PayrollAgent.Domain;

/// <summary>Money is held as decimal rupees. These helpers keep rounding consistent.</summary>
public static class Money
{
    /// <summary>Nearest whole rupee, halves rounded up (away from zero).</summary>
    public static decimal Rupee(decimal amount) => Math.Round(amount, 0, MidpointRounding.AwayFromZero);

    /// <summary>Next whole rupee up.</summary>
    public static decimal CeilRupee(decimal amount) => Math.Ceiling(amount);

    /// <summary>Nearest paisa.</summary>
    public static decimal Paise(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);
}
