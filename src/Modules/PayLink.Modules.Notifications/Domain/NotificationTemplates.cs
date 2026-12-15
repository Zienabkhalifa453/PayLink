using System.Globalization;
using PayLink.Contracts.Payments;

namespace PayLink.Modules.Notifications.Domain;

/// <summary>
/// The US-8.01 texts. Completed: reference, biller and total. Failed: the reason and that the money was
/// returned. Unknown and Rejected payments publish no event, so they send nothing (AC3).
/// </summary>
public static class NotificationTemplates
{
    private static readonly Dictionary<string, string> _billerNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["electroco"] = "ElectroCo",
        ["aquaco"] = "AquaCo",
        ["topupnet"] = "TopUpNet",
    };

    public static NotificationMessage For(PaymentCompleted completed)
    {
        ArgumentNullException.ThrowIfNull(completed);
        return new NotificationMessage(
            "Payment complete",
            $"PayLink: you paid EGP {Money(completed.Total)} to {BillerName(completed.BillerCode)}. Reference {completed.Reference}.");
    }

    public static NotificationMessage For(PaymentFailed failed)
    {
        ArgumentNullException.ThrowIfNull(failed);
        return new NotificationMessage(
            "Payment failed",
            $"PayLink: your payment to {BillerName(failed.BillerCode)} did not go through. {failed.FailureReason} "
            + $"EGP {Money(failed.Total)} was returned to your wallet. Reference {failed.Reference}.");
    }

    /// <summary>The name customers know; a biller added later shows its code until it is listed here.</summary>
    private static string BillerName(string code) =>
        _billerNames.TryGetValue(code, out var name) ? name : code.ToUpperInvariant();

    private static string Money(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);
}
