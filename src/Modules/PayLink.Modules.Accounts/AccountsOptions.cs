using PayLink.SharedKernel.Security;

namespace PayLink.Modules.Accounts;

/// <summary>Accounts and wallet settings, bound from the "Accounts" section of appsettings.json.</summary>
public sealed class AccountsOptions
{
    public const string SectionName = "Accounts";

    /// <summary>Top-up bounds, keys topup.min and topup.max (D-07).</summary>
    public TopUpLimitOptions TopUp { get; set; } = new();

    /// <summary>How long an Idempotency-Key is remembered (D-08, D-33).</summary>
    public int IdempotencyTtlHours { get; set; } = 24;

    /// <summary>
    /// Users created at startup if their phone is not registered yet. Set only in
    /// appsettings.Development.json, so local runs have an admin and a support employee.
    /// </summary>
    public List<SeedUserOptions> SeedUsers { get; set; } = [];
}

public sealed class TopUpLimitOptions
{
    public decimal Min { get; set; } = 5m;

    public decimal Max { get; set; } = 10_000m;
}

public sealed class SeedUserOptions
{
    public string Phone { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    /// <summary>One of <see cref="Roles"/>.</summary>
    public string Role { get; set; } = string.Empty;

    /// <summary>Agents only.</summary>
    public string? ShopName { get; set; }
}
