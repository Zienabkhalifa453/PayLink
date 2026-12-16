using System.Globalization;

namespace PayLink.Modules.Fraud.Domain.Rules;

/// <summary>Amounts in customer messages.</summary>
internal static class Display
{
    /// <summary>5000 → "5,000", 5000.5 → "5,000.5".</summary>
    public static string Pounds(decimal amount) => amount.ToString("#,0.##", CultureInfo.InvariantCulture);

    /// <summary>4647.5 → "4,647.50".</summary>
    public static string PoundsAndPiasters(decimal amount) => amount.ToString("#,0.00", CultureInfo.InvariantCulture);
}
