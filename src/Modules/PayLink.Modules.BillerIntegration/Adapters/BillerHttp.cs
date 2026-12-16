namespace PayLink.Modules.BillerIntegration.Adapters;

internal static class BillerHttp
{
    /// <summary>The named HttpClient every adapter uses; its base address is Billers:MockBaseUrl. Tests replace its handler.</summary>
    public const string ClientName = "billers";

    public static Uri Path(BillerConnectionOptions options, string relative) =>
        new($"{options.BasePath.Trim('/')}/{relative}", UriKind.Relative);
}
