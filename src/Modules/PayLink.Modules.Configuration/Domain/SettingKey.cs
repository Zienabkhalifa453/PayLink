using System.Globalization;

namespace PayLink.Modules.Configuration.Domain;

/// <summary>What kind of number a setting holds, and so how it is checked.</summary>
public enum SettingKind
{
    /// <summary>EGP, at most 2 decimals.</summary>
    Money,

    /// <summary>A share between 0 and 1, e.g. 0.015.</summary>
    Rate,

    /// <summary>A whole number: payments, seconds, minutes, hours.</summary>
    Count,
}

/// <summary>
/// One requirements Appendix A key that an admin may change at runtime (US-11.01), the configuration path it
/// overrides, and the range it must stay in.
/// </summary>
public sealed record SettingKey(string Key, string Path, SettingKind Kind, decimal Min, decimal Max, string Description)
{
    /// <summary>The value written the one way PayLink stores it, or null when it is not a valid value of this kind and range.</summary>
    public string? Normalize(string? value)
    {
        if (!decimal.TryParse(value?.Trim(), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
            || number < Min || number > Max)
        {
            return null;
        }

        return Kind switch
        {
            SettingKind.Money when decimal.Round(number, 2) == number => number.ToString("0.00", CultureInfo.InvariantCulture),
            SettingKind.Rate => number.ToString(CultureInfo.InvariantCulture),
            SettingKind.Count when decimal.Truncate(number) == number => decimal.ToInt64(number).ToString(CultureInfo.InvariantCulture),
            _ => null,
        };
    }
}

/// <summary>The keys of US-11.01 / NFR-08 that can change without a redeploy, with their configuration paths.</summary>
public static class SettingKeys
{
    private const decimal MaxMoney = 1_000_000m;

    public static IReadOnlyList<SettingKey> All { get; } =
    [
        new("fees.electricity.fixed", "Fees:Categories:Electricity:Amount", SettingKind.Money, 0m, MaxMoney, "Electricity fee per payment, EGP"),
        new("fees.water.fixed", "Fees:Categories:Water:Amount", SettingKind.Money, 0m, MaxMoney, "Water fee per payment, EGP"),
        new("fees.mobile.rate", "Fees:Categories:Mobile:Rate", SettingKind.Rate, 0m, 1m, "Mobile top-up fee, share of the amount"),
        new("fees.mobile.min", "Fees:Categories:Mobile:Minimum", SettingKind.Money, 0m, MaxMoney, "Smallest mobile top-up fee, EGP"),
        new("fees.internet.threshold", "Fees:Categories:Internet:Tiers:0:UpTo", SettingKind.Money, 0.01m, MaxMoney, "Internet: bills up to this amount pay the low fee"),
        new("fees.internet.low", "Fees:Categories:Internet:Tiers:0:Fee", SettingKind.Money, 0m, MaxMoney, "Internet fee up to the threshold, EGP"),
        new("fees.internet.high", "Fees:Categories:Internet:Tiers:1:Fee", SettingKind.Money, 0m, MaxMoney, "Internet fee above the threshold, EGP"),
        new("commission.agent.rate", "Fees:AgentCommissionRate", SettingKind.Rate, 0m, 1m, "Agent commission, share of the fee (D-05)"),
        new("limits.daily.basic", "Fraud:DailyLimits:Basic", SettingKind.Money, 0.01m, MaxMoney * 10, "Daily limit, basic customers, EGP"),
        new("limits.daily.verified", "Fraud:DailyLimits:Verified", SettingKind.Money, 0.01m, MaxMoney * 10, "Daily limit, verified customers, EGP"),
        new("limits.payment.min", "Fraud:PaymentAmount:Min", SettingKind.Money, 0.01m, MaxMoney, "Smallest payment, EGP"),
        new("limits.payment.max", "Fraud:PaymentAmount:Max", SettingKind.Money, 0.01m, MaxMoney, "Largest payment, EGP"),
        new("topup.min", "Accounts:TopUp:Min", SettingKind.Money, 0.01m, MaxMoney, "Smallest top-up, EGP"),
        new("topup.max", "Accounts:TopUp:Max", SettingKind.Money, 0.01m, MaxMoney, "Largest top-up, EGP"),
        new("fraud.velocity.max_payments", "Fraud:Velocity:MaxPayments", SettingKind.Count, 1m, 1_000m, "Payments allowed within the velocity window"),
        new("fraud.velocity.window_seconds", "Fraud:Velocity:WindowSeconds", SettingKind.Count, 1m, 86_400m, "Velocity window, seconds"),
        new("fraud.velocity.block_minutes", "Fraud:Velocity:BlockMinutes", SettingKind.Count, 1m, 10_080m, "VELOCITY block length, minutes"),
        new("quote.ttl_minutes", "Payments:QuoteTtlMinutes", SettingKind.Count, 1m, 1_440m, "How long a Quote can be paid, minutes"),
        new("idempotency.ttl_hours", "Payments:IdempotencyTtlHours", SettingKind.Count, 1m, 720m, "How long an Idempotency-Key returns the first payment, hours"),
    ];

    /// <summary>Pairs that must stay in order, lower first (US-11.01 AC3).</summary>
    public static IReadOnlyList<(string Lower, string Higher)> Ordered { get; } =
    [
        ("limits.daily.basic", "limits.daily.verified"),
        ("limits.payment.min", "limits.payment.max"),
        ("topup.min", "topup.max"),
    ];

    public static SettingKey? Find(string? key) =>
        All.FirstOrDefault(k => string.Equals(k.Key, key?.Trim(), StringComparison.OrdinalIgnoreCase));
}
