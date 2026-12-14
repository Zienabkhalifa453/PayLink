namespace PayLink.Modules.Fees.Application.Strategies;

/// <summary>
/// Strategy pattern: one way of turning a bill amount into a fee (§2.6).
/// Adding a fee type means adding a class, not editing a switch (open/closed).
/// </summary>
internal interface IFeeStrategy
{
    /// <summary>The fee for <paramref name="amount"/>; the caller rounds it (D-04).</summary>
    decimal Calculate(decimal amount);
}
