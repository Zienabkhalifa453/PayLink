namespace PayLink.SharedKernel;

/// <summary>
/// Money rules shared by every module (brief §2.6 "Rounding", decision D-04).
/// All amounts are <see cref="decimal"/> Egyptian pounds; never <c>double</c> or <c>float</c>.
/// </summary>
public static class Money
{
    public const string Currency = "EGP";

    /// <summary>Number of decimal places kept for every stored or displayed amount.</summary>
    public const int Scale = 2;

    /// <summary>
    /// Rounds to 2 decimal places, half away from zero (the "HALF_UP" rule of D-04):
    /// 1.495 becomes 1.50, 1.494 becomes 1.49.
    /// </summary>
    public static decimal Round(decimal amount) =>
        Math.Round(amount, Scale, MidpointRounding.AwayFromZero);
}
