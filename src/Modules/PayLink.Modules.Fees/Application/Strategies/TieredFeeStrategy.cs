namespace PayLink.Modules.Fees.Application.Strategies;

/// <summary>A fee per amount band: internet, 2 EGP up to 200 and 4 EGP above.</summary>
/// <param name="tiers">Bands in ascending order; the last one has no upper limit (checked by the factory).</param>
internal sealed class TieredFeeStrategy(IReadOnlyList<FeeTierOptions> tiers) : IFeeStrategy
{
    // "Up to" is inclusive: 200.00 is in the "up to 200" band (D-04).
    public decimal Calculate(decimal amount) =>
        tiers.First(t => t.UpTo is null || amount <= t.UpTo).Fee;
}
