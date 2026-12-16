using PayLink.SharedKernel.Results;

namespace PayLink.Modules.Fraud.Domain.Rules;

/// <summary>FR-21: a support employee blocked the account.</summary>
internal sealed class ManualBlockRule : FraudRule
{
    public static readonly Error Blocked = new(
        "ACCOUNT_BLOCKED",
        "Your account is blocked. Please contact customer support.");

    protected override Result Check(FraudCheckContext context) =>
        context.AccountBlocked ? Result.Failure(Blocked) : Result.Success();
}
