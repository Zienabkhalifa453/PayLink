using System.Text.RegularExpressions;

namespace PayLink.Modules.Accounts.Domain;

/// <summary>Egyptian mobile numbers: 11 digits starting 010, 011, 012 or 015.</summary>
public static partial class PhoneNumber
{
    public const string Example = "01012345678";

    public static bool IsValid(string? phone) => phone is not null && EgyptianMobile().IsMatch(phone);

    [GeneratedRegex("^01[0125][0-9]{8}$", RegexOptions.CultureInvariant)]
    private static partial Regex EgyptianMobile();
}
