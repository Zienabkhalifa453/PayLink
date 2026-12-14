namespace PayLink.Modules.Fees.Application.Strategies;

/// <summary>
/// Decorator pattern: wraps the promoted biller's normal strategy and charges 0 while the
/// promotion runs (start inclusive, end exclusive, D-04). Outside that window it asks the
/// wrapped strategy, so the normal fee rules never need to know promotions exist.
/// The clock is read on every call, so a promotion starts and ends without a restart.
/// </summary>
internal sealed class PromotionFeeDecorator(IFeeStrategy inner, PromotionOptions promotion, TimeProvider clock)
    : IFeeStrategy
{
    public decimal Calculate(decimal amount)
    {
        var now = clock.GetUtcNow();
        return now >= promotion.Start && now < promotion.End ? 0m : inner.Calculate(amount);
    }
}
