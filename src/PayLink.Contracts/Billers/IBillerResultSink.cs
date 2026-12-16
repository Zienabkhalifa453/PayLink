namespace PayLink.Contracts.Billers;

/// <summary>
/// Where biller answers that arrive on their own (callbacks, D-12) are delivered.
/// Implemented by the Payments module; called by Biller Integration.
/// </summary>
public interface IBillerResultSink
{
    Task<BillerResultEffect> ApplyAsync(
        string reference,
        BillerAnswer answer,
        BillerAnswerSource source,
        CancellationToken cancellationToken = default);
}

/// <summary>How an answer reached PayLink; kept in the payment's answer log.</summary>
public enum BillerAnswerSource
{
    /// <summary>The direct reply to the payment request.</summary>
    Reply,

    /// <summary>A reply that came after the timeout, when the payment was already Unknown (D-32).</summary>
    LateReply,

    /// <summary>A callback, e.g. from TopUpNet.</summary>
    Callback,

    /// <summary>A status inquiry for an Unknown payment (D-31).</summary>
    StatusQuery,

    /// <summary>The biller's settlement file, read by the nightly reconciliation (D-13).</summary>
    Reconciliation,
}

/// <summary>What an answer did to the payment.</summary>
public enum BillerResultEffect
{
    /// <summary>The payment moved on (e.g. to Completed).</summary>
    Applied,

    /// <summary>The payment already had this result; nothing changed (hard case #6).</summary>
    Duplicate,

    /// <summary>The answer contradicts a final result; nothing changed and support is told (D-23).</summary>
    Conflict,

    /// <summary>Not a final answer (e.g. "still pending"); nothing changed.</summary>
    NoChange,

    /// <summary>No payment has this reference (D-23: rejected).</summary>
    UnknownReference,
}
