namespace PayLink.Modules.Payments.Domain;

/// <summary>
/// What a biller outcome (confirm or refuse, from a reply, callback, re-query or settlement file)
/// did to a payment. Outcomes come from outside PayLink, so they never throw.
/// </summary>
public enum TransitionResult
{
    /// <summary>The payment moved to Completed or Failed.</summary>
    Applied,

    /// <summary>The payment already had this outcome (e.g. a second "success" callback, hard case #6). Nothing changed.</summary>
    IgnoredDuplicate,

    /// <summary>The outcome contradicts the payment's state (e.g. the biller confirms a refunded payment). Nothing changed; support must review it.</summary>
    Conflict,
}
