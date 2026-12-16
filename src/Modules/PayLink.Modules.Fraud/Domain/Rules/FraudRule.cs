using PayLink.SharedKernel.Results;

namespace PayLink.Modules.Fraud.Domain.Rules;

/// <summary>
/// Chain of Responsibility: each rule checks one thing and either stops the chain with a
/// failure or passes the payment to the next rule. The order of the links is the order of D-37,
/// so the first failing rule wins. A new rule is a new class plus one link, not a new if-branch.
/// </summary>
internal abstract class FraudRule
{
    private FraudRule? _next;

    /// <summary>Links <paramref name="next"/> after this rule and returns it, so links can be chained.</summary>
    public FraudRule Then(FraudRule next)
    {
        _next = next;
        return next;
    }

    public Result Evaluate(FraudCheckContext context)
    {
        var result = Check(context);
        return result.IsFailure || _next is null ? result : _next.Evaluate(context);
    }

    /// <summary>This rule's own check only.</summary>
    protected abstract Result Check(FraudCheckContext context);
}
