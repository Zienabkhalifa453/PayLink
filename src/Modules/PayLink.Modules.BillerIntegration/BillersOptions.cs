namespace PayLink.Modules.BillerIntegration;

/// <summary>How PayLink talks to billers, bound from the "Billers" section (keys billers.* of Appendix A).</summary>
public sealed class BillersOptions
{
    public const string SectionName = "Billers";

    /// <summary>Where the mock billers run; every adapter's path is relative to it.</summary>
    public string MockBaseUrl { get; set; } = "http://localhost:5090";

    /// <summary>billers.timeout.live_seconds: the longest a customer waits for a biller (§2.6, 10 s).</summary>
    public int LiveTimeoutSeconds { get; set; } = 10;

    /// <summary>After the live timeout, how long PayLink keeps listening for a late answer (D-32).</summary>
    public int LateAnswerWaitSeconds { get; set; } = 120;

    /// <summary>How long PayLink waits for a settlement file to download (reconciliation, D-13).</summary>
    public int SettlementTimeoutSeconds { get; set; } = 30;
}

/// <summary>One biller error code translated into PayLink's terms (US-5.02).</summary>
public sealed class BillerErrorOptions
{
    /// <summary>PayLink's code, e.g. ACCOUNT_CLOSED.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>The clear reason the customer reads.</summary>
    public string Reason { get; set; } = string.Empty;
}

/// <summary>Settings every adapter has: where the biller is and what its error codes mean.</summary>
public abstract class BillerConnectionOptions
{
    /// <summary>The biller's path under <see cref="BillersOptions.MockBaseUrl"/>.</summary>
    public string BasePath { get; set; } = string.Empty;

    /// <summary>The biller's error codes that PayLink knows. Any other code becomes BILLER_REFUSED.</summary>
    public Dictionary<string, BillerErrorOptions> Errors { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class ElectroCoOptions : BillerConnectionOptions
{
    public const string SectionName = "Billers:ElectroCo";

    /// <summary>
    /// billers.electroco.api_version: "v1" (amounts in pounds) or "v2" (whole piasters, signed requests, US-5.05).
    /// Read on every call, so a change applies without a restart.
    /// </summary>
    public string ApiVersion { get; set; } = "v1";

    /// <summary>ElectroCo API v2's path under <see cref="BillersOptions.MockBaseUrl"/>; <see cref="BillerConnectionOptions.BasePath"/> is v1's.</summary>
    public string V2BasePath { get; set; } = "electroco/api/v2";

    /// <summary>The key ElectroCo issued for signing v2 requests. Only in development settings or an environment secret.</summary>
    public string SigningKey { get; set; } = string.Empty;

    internal bool UsesV2 => ApiVersion == "v2";
}

public sealed class AquaCoOptions : BillerConnectionOptions
{
    public const string SectionName = "Billers:AquaCo";
}

public sealed class TopUpNetOptions : BillerConnectionOptions
{
    public const string SectionName = "Billers:TopUpNet";

    /// <summary>The URL TopUpNet calls with the result: PayLink's callback endpoint as TopUpNet can reach it.</summary>
    public string CallbackUrl { get; set; } = string.Empty;

    /// <summary>Shared secret that signs callbacks (D-23). Only in development settings or an environment secret.</summary>
    public string CallbackSecret { get; set; } = string.Empty;

    /// <summary>billers.topupnet.callback_timeout_minutes: no callback within this → Unknown (D-12, 30 min).</summary>
    public int CallbackTimeoutMinutes { get; set; } = 30;
}
