using PayLink.Modules.Fraud.Domain.Rules;
using PayLink.SharedKernel.Results;

namespace PayLink.Modules.Fraud.Domain;

/// <summary>
/// Decides whether a new payment may go ahead (FR-18, FR-19, FR-21).
/// Checks run in the order of D-37 and the first failure wins:
/// manual block → velocity → single-payment range → daily limit.
/// </summary>
public sealed class FraudPolicy
{
    private readonly FraudRule _chain;

    public FraudPolicy(FraudOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        // The order of these links is D-37.
        _chain = new ManualBlockRule();
        _chain
            .Then(new VelocityRule(options.Velocity))
            .Then(new AmountRangeRule(options.PaymentAmount))
            .Then(new DailyLimitRule(options.DailyLimits));
    }

    public Result Evaluate(FraudCheckContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _chain.Evaluate(context);
    }
}
