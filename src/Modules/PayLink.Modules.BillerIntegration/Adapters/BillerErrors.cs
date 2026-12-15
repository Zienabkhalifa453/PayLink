using Microsoft.Extensions.Logging;
using PayLink.Contracts.Billers;
using PayLink.SharedKernel.Results;

namespace PayLink.Modules.BillerIntegration.Adapters;

internal static partial class BillerErrors
{
    public static readonly Error BillNotFound = Error.NotFound("BILL_NOT_FOUND", "The biller has no bill for this number.");

    public static Error InvalidInput(string message) => new("INVALID_INPUT", message, ErrorKind.Validation);

    /// <summary>
    /// The biller's refusal in PayLink's terms: a known code gets its clear reason; any other code becomes
    /// the generic BILLER_REFUSED and is logged, so it can be added to the mapping (US-5.02 AC3).
    /// </summary>
    public static BillerAnswer Refusal(
        string billerName, BillerConnectionOptions options, string? rawCode, ILogger logger)
    {
        if (rawCode is not null && options.Errors.TryGetValue(rawCode, out var known))
        {
            return BillerAnswer.Refused(known.Code, known.Reason, rawCode);
        }

        LogUnmappedCode(logger, billerName, rawCode ?? "(none)");
        return BillerAnswer.Refused("BILLER_REFUSED", $"{billerName} refused the payment.", rawCode);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Biller} refused with error code {Code}, which has no mapping: BILLER_REFUSED was used.")]
    private static partial void LogUnmappedCode(ILogger logger, string biller, string code);
}
