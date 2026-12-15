namespace PayLink.Modules.Reconciliation.Domain;

/// <summary>What reconciliation found about a payment or a line of a settlement file (US-10.01, D-13, D-17).</summary>
public static class FindingTypes
{
    /// <summary>Unknown, and in the biller's file: the payment is completed.</summary>
    public const string ResolvedCompleted = "RESOLVED_COMPLETED";

    /// <summary>Unknown, and not in a received file: the payment fails and the money goes back.</summary>
    public const string ResolvedRefunded = "RESOLVED_REFUNDED";

    /// <summary>Hard case #7: PayLink returned the money but the biller lists the payment as paid. Flagged only.</summary>
    public const string RefundedButPaid = "REFUNDED_BUT_PAID";

    /// <summary>Completed at PayLink, but not in the biller's file. Flagged only.</summary>
    public const string MissingInFile = "MISSING_IN_FILE";

    /// <summary>The file's amount is not what PayLink sent. Flagged only.</summary>
    public const string AmountMismatch = "AMOUNT_MISMATCH";

    /// <summary>A line whose reference is not a PayLink payment of that biller and day. Flagged only.</summary>
    public const string UnknownToPayLink = "UNKNOWN_TO_PAYLINK";

    /// <summary>No file by reconciliation.file_due_time: payments stay Unknown (D-17).</summary>
    public const string FileMissing = "FILE_MISSING";

    /// <summary>Still Unknown after unknown.escalation_hours: a person must look.</summary>
    public const string UnknownTooLong = "UNKNOWN_TOO_LONG";

    /// <summary>Only the two resolutions change a payment; everything else is a flag for support (D-13).</summary>
    public static bool ChangesThePayment(string type) => type is ResolvedCompleted or ResolvedRefunded;
}
