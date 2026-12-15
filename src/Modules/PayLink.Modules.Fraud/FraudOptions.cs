namespace PayLink.Modules.Fraud;

/// <summary>
/// Limits and velocity settings, bound from the "Fraud" section of appsettings.json (§2.6).
/// </summary>
public sealed class FraudOptions
{
    public const string SectionName = "Fraud";

    public DailyLimitOptions DailyLimits { get; set; } = new();

    public AmountRangeOptions PaymentAmount { get; set; } = new();

    public VelocityOptions Velocity { get; set; } = new();
}

/// <summary>Most a customer may pay per Cairo calendar day, bill amount plus fee (D-01).</summary>
public sealed class DailyLimitOptions
{
    public decimal Basic { get; set; }

    public decimal Verified { get; set; }

    /// <summary>Whose calendar day the limit counts (D-01, key limits.daily.timezone).</summary>
    public string TimeZone { get; set; } = "Africa/Cairo";
}

/// <summary>Smallest and largest single bill amount, without the fee (D-02).</summary>
public sealed class AmountRangeOptions
{
    public decimal Min { get; set; }

    public decimal Max { get; set; }
}

/// <summary>More than <see cref="MaxPayments"/> payments in <see cref="WindowSeconds"/> blocks for <see cref="BlockMinutes"/> (D-14).</summary>
public sealed class VelocityOptions
{
    public int MaxPayments { get; set; }

    public int WindowSeconds { get; set; }

    public int BlockMinutes { get; set; }
}
