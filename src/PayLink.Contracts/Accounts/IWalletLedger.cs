using PayLink.SharedKernel.Results;

namespace PayLink.Contracts.Accounts;

/// <summary>
/// The wallet operations of a payment (§2.3), implemented by the Accounts module.
/// Every call writes balanced ledger entries in one database transaction, and every call
/// is safe to repeat for the same payment (a retry never moves money twice).
/// </summary>
public interface IWalletLedger
{
    /// <summary>
    /// Moves amount + fee from available to held. Fails with INSUFFICIENT_FUNDS.
    /// Concurrent holds on one wallet are serialised, so they can never overdraw it (hard case #4).
    /// </summary>
    Task<Result> HoldAsync(FundsHold hold, CancellationToken cancellationToken = default);

    /// <summary>The payment failed: the held money goes back to available (D-10).</summary>
    Task<Result> ReleaseAsync(Guid paymentId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The payment completed: the held money leaves the wallet; the amount goes to the biller
    /// settlement account, the fee to PayLink's fee income, and the commission from fee income to the agent (D-05).
    /// </summary>
    Task<Result> CaptureAsync(PaymentCapture capture, CancellationToken cancellationToken = default);
}

/// <param name="WalletOwnerId">Whose wallet pays: the customer's, or the agent's for an agent payment (D-06).</param>
/// <param name="Amount">Bill amount + fee.</param>
/// <param name="Reference">The payment reference, copied to the ledger entries.</param>
public sealed record FundsHold(Guid PaymentId, Guid WalletOwnerId, decimal Amount, string Reference);

/// <param name="Amount">Bill amount, without the fee.</param>
/// <param name="AgentId">The agent who earns <paramref name="Commission"/>, or null.</param>
public sealed record PaymentCapture(Guid PaymentId, decimal Amount, decimal Fee, Guid? AgentId, decimal Commission, string Reference);
