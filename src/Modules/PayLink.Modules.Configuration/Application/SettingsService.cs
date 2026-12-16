using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PayLink.Contracts.Audit;
using PayLink.Modules.Configuration.Domain;
using PayLink.Modules.Configuration.Infrastructure;
using PayLink.SharedKernel.Results;

namespace PayLink.Modules.Configuration.Application;

/// <summary>
/// US-11.01 (FR-24): an admin reads and changes fee and limit values while the API runs. A change is checked
/// (CONFIG_INVALID), saved as a new version with who, when and why, audited (US-9.02 AC2) and applied at once.
/// </summary>
public sealed class SettingsService(
    ConfigurationDbContext db,
    IConfiguration configuration,
    SettingsReloader reloader,
    IAuditTrail audit,
    TimeProvider clock)
{
    public static readonly Error KeyNotFound = Error.NotFound("CONFIG_KEY_NOT_FOUND", "There is no setting with this key that can be changed at runtime.");

    public async Task<IReadOnlyList<SettingView>> ListAsync(CancellationToken ct)
    {
        var latest = await LatestVersionsAsync(ct);
        return SettingKeys.All.Select(key => ViewOf(key, latest.GetValueOrDefault(key.Key))).ToList();
    }

    public async Task<Result<SettingView>> GetAsync(string key, CancellationToken ct)
    {
        if (SettingKeys.Find(key) is not { } setting)
        {
            return KeyNotFound;
        }

        return ViewOf(setting, await LatestAsync(setting.Key, ct));
    }

    public async Task<Result<IReadOnlyList<SettingVersionView>>> VersionsAsync(string key, CancellationToken ct)
    {
        if (SettingKeys.Find(key) is not { } setting)
        {
            return KeyNotFound;
        }

        IReadOnlyList<SettingVersionView> versions = await db.SettingVersions.AsNoTracking()
            .Where(v => v.Key == setting.Key)
            .OrderByDescending(v => v.Version)
            .Select(v => new SettingVersionView(v.Key, v.Version, v.Value, v.PreviousValue, v.ChangedBy, v.ChangedAt, v.Reason))
            .ToListAsync(ct);
        return Result.Success(versions);
    }

    public async Task<Result<SettingView>> SetAsync(Guid adminId, string key, ChangeSettingRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (SettingKeys.Find(key) is not { } setting)
        {
            return KeyNotFound;
        }

        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Length > 500)
        {
            return Error.Validation("reason is required (at most 500 characters): the audit records why the value changed.");
        }

        var value = setting.Normalize(request.Value);
        if (value is null)
        {
            return Invalid($"{setting.Key} must be {Describe(setting)}.");
        }

        var orderProblem = CheckOrder(setting, value);
        if (orderProblem is not null)
        {
            return Invalid(orderProblem);
        }

        var previous = configuration[setting.Path] ?? string.Empty;
        var latest = await LatestAsync(setting.Key, ct);
        var version = SettingVersion.Create(
            setting.Key, (latest?.Version ?? 0) + 1, value, previous, adminId, clock.GetUtcNow(), request.Reason.Trim());
        db.SettingVersions.Add(version);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Another admin saved version n of this key at the same moment.
            return Error.Conflict("CONFIG_CHANGED_CONCURRENTLY", "Someone else changed this setting just now. Read it again and retry.");
        }

        await reloader.ReloadAsync(ct);
        await audit.RecordAsync(
            new AuditEntry(adminId, "CONFIG_CHANGED", null, version.Reason, $"{setting.Key}: {previous} -> {value} (version {version.Version})"), ct);
        return ViewOf(setting, version);
    }

    private static Error Invalid(string message) => new("CONFIG_INVALID", message, ErrorKind.Validation);

    private static string Describe(SettingKey setting) => setting.Kind switch
    {
        SettingKind.Money => $"an amount from {setting.Min:0.00} to {setting.Max:0.00} with at most 2 decimals",
        SettingKind.Rate => $"a share from {setting.Min} to {setting.Max}, e.g. 0.40",
        _ => $"a whole number from {setting.Min:0} to {setting.Max:0}",
    };

    /// <summary>US-11.01 AC3: e.g. limits.daily.basic may not go above limits.daily.verified.</summary>
    private string? CheckOrder(SettingKey setting, string value)
    {
        foreach (var (lower, higher) in SettingKeys.Ordered)
        {
            var other = setting.Key == lower ? higher : setting.Key == higher ? lower : null;
            if (other is null || SettingKeys.Find(other) is not { } otherKey
                || !decimal.TryParse(configuration[otherKey.Path], System.Globalization.CultureInfo.InvariantCulture, out var otherValue))
            {
                continue;
            }

            var number = decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
            if (setting.Key == lower ? number > otherValue : number < otherValue)
            {
                return $"{lower} may not be above {higher} ({(setting.Key == lower ? otherValue : number)}).";
            }
        }

        return null;
    }

    private SettingView ViewOf(SettingKey setting, SettingVersion? latest) =>
        new(setting.Key, configuration[setting.Path] ?? string.Empty, latest?.Version ?? 0, latest?.ChangedBy, latest?.ChangedAt, setting.Description);

    private Task<SettingVersion?> LatestAsync(string key, CancellationToken ct) =>
        db.SettingVersions.AsNoTracking().Where(v => v.Key == key).OrderByDescending(v => v.Version).FirstOrDefaultAsync(ct);

    private async Task<Dictionary<string, SettingVersion>> LatestVersionsAsync(CancellationToken ct) =>
        (await db.SettingVersions.AsNoTracking()
            .Where(v => v.Version == db.SettingVersions.Where(o => o.Key == v.Key).Max(o => o.Version))
            .ToListAsync(ct))
        .ToDictionary(v => v.Key, StringComparer.OrdinalIgnoreCase);
}

public sealed record ChangeSettingRequest(string? Value, string? Reason);

/// <param name="Value">The value in force now: the newest version, or appsettings.json when <paramref name="Version"/> is 0.</param>
public sealed record SettingView(string Key, string Value, int Version, Guid? ChangedBy, DateTimeOffset? ChangedAt, string Description);

public sealed record SettingVersionView(string Key, int Version, string Value, string PreviousValue, Guid ChangedBy, DateTimeOffset ChangedAt, string Reason);
