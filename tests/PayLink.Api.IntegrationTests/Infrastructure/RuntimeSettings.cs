using Microsoft.Extensions.Configuration;

namespace PayLink.Api.IntegrationTests.Infrastructure;

/// <summary>
/// Settings a test changes while the API runs, as an operator would edit configuration: the API sees them
/// through IOptionsMonitor, with no restart. The last configuration source, so it wins over appsettings.
/// </summary>
public sealed class RuntimeSettings : ConfigurationProvider, IConfigurationSource
{
    private readonly object _gate = new();

    public IConfigurationProvider Build(IConfigurationBuilder builder) => this;

    /// <summary>Sets the values now; disposing the result puts the earlier values back.</summary>
    public IDisposable Use(IReadOnlyDictionary<string, string?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        Dictionary<string, string?> before;
        lock (_gate)
        {
            before = values.Keys.ToDictionary(key => key, key => Data.TryGetValue(key, out var value) ? value : null, StringComparer.OrdinalIgnoreCase);
            foreach (var (key, value) in values)
            {
                Set(key, value);
            }
        }

        OnReload();
        return new Restore(this, before);
    }

    private void Put(IReadOnlyDictionary<string, string?> values)
    {
        lock (_gate)
        {
            foreach (var (key, value) in values)
            {
                if (value is null)
                {
                    Data.Remove(key);
                }
                else
                {
                    Set(key, value);
                }
            }
        }

        OnReload();
    }

    private sealed class Restore(RuntimeSettings settings, IReadOnlyDictionary<string, string?> before) : IDisposable
    {
        public void Dispose() => settings.Put(before);
    }
}
