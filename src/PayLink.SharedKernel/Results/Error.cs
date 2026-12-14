namespace PayLink.SharedKernel.Results;

/// <summary>
/// A business failure that is expected and shown to the caller, e.g. INSUFFICIENT_FUNDS.
/// <paramref name="Code"/> is stable and machine-readable (clients and tests check it);
/// <paramref name="Message"/> is the clear reason a customer or support employee reads (FR-18).
/// </summary>
public sealed record Error(string Code, string Message)
{
    /// <summary>The "no error" value carried by a successful result.</summary>
    public static readonly Error None = new(string.Empty, string.Empty);
}
