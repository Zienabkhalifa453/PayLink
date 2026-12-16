namespace PayLink.SharedKernel.Security;

/// <summary>
/// Access-token settings, bound from the "Auth" section. The signing key is a secret:
/// it is set in appsettings.Development.json for local runs only, and by the
/// Auth__SigningKey environment variable everywhere else.
/// </summary>
public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    public string Issuer { get; set; } = "paylink";

    public string Audience { get; set; } = "paylink-api";

    /// <summary>HMAC-SHA256 key, at least 32 bytes.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public int TokenLifetimeMinutes { get; set; } = 60;
}
