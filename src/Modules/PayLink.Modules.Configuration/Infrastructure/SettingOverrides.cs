using Microsoft.Extensions.Configuration;

namespace PayLink.Modules.Configuration.Infrastructure;

/// <summary>
/// The admins' values (US-11.01) as a configuration source, added after appsettings.json and the environment, so it
/// wins over them. When the values change it raises the configuration reload, and every module that reads its
/// settings through IOptionsSnapshot (Fees, Fraud, Payments, Accounts) uses the new value from its next request.
/// It starts empty; <see cref="SettingsReloader"/> fills it from the database once the API has started.
/// </summary>
public sealed class SettingOverrides : ConfigurationProvider, IConfigurationSource
{
    public IConfigurationProvider Build(IConfigurationBuilder builder) => this;

    /// <summary>Replaces every override (configuration path → value); raises a reload only when something changed.</summary>
    public void Replace(IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var changed = values.Count != Data.Count
            || values.Any(v => !Data.TryGetValue(v.Key, out var current) || current != v.Value);
        if (!changed)
        {
            return;
        }

        Data = values.ToDictionary(v => v.Key, v => (string?)v.Value, StringComparer.OrdinalIgnoreCase);
        OnReload();
    }
}
