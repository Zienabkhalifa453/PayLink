namespace PayLink.MockBillers;

/// <summary>Timings of the mocks, bound from the "Mock" configuration section. Tests shorten them.</summary>
public sealed class MockOptions
{
    public const string SectionName = "Mock";

    /// <summary>ElectroCo's slow scenario answers after this many seconds (hard case #2: 12 s).</summary>
    public double ElectroCoSlowSeconds { get; set; } = 12;

    /// <summary>AquaCo is slow but answers within 10 s (US-5.02: 3.9 s).</summary>
    public int AquaCoDelayMilliseconds { get; set; } = 3_900;

    /// <summary>How long TopUpNet takes before it sends the callback.</summary>
    public int TopUpNetCallbackDelayMilliseconds { get; set; } = 2_000;

    /// <summary>Shared secret that signs TopUpNet callbacks (D-23). PayLink has the same value.</summary>
    public string TopUpNetCallbackSecret { get; set; } = "local-topupnet-callback-secret";

    /// <summary>The key ElectroCo API v2 checks request signatures with (US-5.05). PayLink has the same value.</summary>
    public string ElectroCoSigningKey { get; set; } = "local-electroco-signing-key";
}
