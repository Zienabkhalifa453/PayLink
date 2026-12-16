namespace PayLink.Modules.Configuration.Domain;

/// <summary>
/// One change of one setting (US-11.01 AC1): the value, the one it replaced, who changed it, when and why.
/// Rows are only ever added; the newest version of a key is its current value.
/// </summary>
public sealed class SettingVersion
{
    private SettingVersion()
    {
    }

    public long Id { get; private set; }

    /// <summary>The Appendix A key, e.g. fees.electricity.fixed.</summary>
    public string Key { get; private set; } = string.Empty;

    /// <summary>1, 2, 3... per key.</summary>
    public int Version { get; private set; }

    public string Value { get; private set; } = string.Empty;

    /// <summary>The value in force before this change (from appsettings.json for version 1).</summary>
    public string PreviousValue { get; private set; } = string.Empty;

    public Guid ChangedBy { get; private set; }

    public DateTimeOffset ChangedAt { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    public static SettingVersion Create(string key, int version, string value, string previousValue, Guid changedBy, DateTimeOffset now, string reason) => new()
    {
        Key = key,
        Version = version,
        Value = value,
        PreviousValue = previousValue,
        ChangedBy = changedBy,
        ChangedAt = now,
        Reason = reason,
    };
}
