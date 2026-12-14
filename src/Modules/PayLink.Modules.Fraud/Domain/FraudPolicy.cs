using PayLink.SharedKernel.Results;

namespace PayLink.Modules.Fraud.Domain;

/// <summary>
/// Decides whether a new payment may go ahead (FR-18, FR-19, FR-21).
/// Checks run in the order of D-37 and the first failure wins:
/// manual block → velocity → single-payment range → daily limit.
/// </summary>
public sealed class FraudPolicy
{
    // TDD red: not implemented yet; FraudPolicyTests describe the expected behaviour.
    public FraudPolicy(FraudOptions options)
    {
    }

    public Result Evaluate(FraudCheckContext context) => throw new NotImplementedException();
}
