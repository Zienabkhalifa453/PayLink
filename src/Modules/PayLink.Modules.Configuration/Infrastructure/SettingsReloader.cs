using Microsoft.EntityFrameworkCore;
using PayLink.Modules.Configuration.Domain;

namespace PayLink.Modules.Configuration.Infrastructure;

/// <summary>Reads the newest version of every key from the database into <see cref="SettingOverrides"/>.</summary>
public sealed class SettingsReloader(ConfigurationDbContext db, SettingOverrides overrides)
{
    public async Task ReloadAsync(CancellationToken ct = default)
    {
        var rows = await db.SettingVersions.AsNoTracking()
            .Where(v => v.Version == db.SettingVersions.Where(o => o.Key == v.Key).Max(o => o.Version))
            .Select(v => new { v.Key, v.Value })
            .ToListAsync(ct);

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            if (SettingKeys.Find(row.Key) is { } key)
            {
                values[key.Path] = row.Value;
            }
        }

        overrides.Replace(values);
    }
}
