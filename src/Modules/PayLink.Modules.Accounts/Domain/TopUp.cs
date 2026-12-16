using System.Globalization;
using System.Security.Cryptography;

namespace PayLink.Modules.Accounts.Domain;

/// <summary>Money added to a wallet (FR-4): by card, or as cash at an agent.</summary>
public sealed class TopUp
{
    private TopUp()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>e.g. TU-20261214-3F9A2C1B7D.</summary>
    public string Reference { get; private set; } = string.Empty;

    public Guid WalletId { get; private set; }

    public decimal Amount { get; private set; }

    public TopUpMethod Method { get; private set; }

    /// <summary>The agent who took the cash, for <see cref="TopUpMethod.AgentCash"/>.</summary>
    public Guid? AgentId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static TopUp ByCard(Guid walletId, decimal amount, DateTimeOffset now) =>
        Create(walletId, amount, TopUpMethod.Card, null, now);

    public static TopUp ByAgentCash(Guid walletId, decimal amount, Guid agentId, DateTimeOffset now) =>
        Create(walletId, amount, TopUpMethod.AgentCash, agentId, now);

    private static TopUp Create(Guid walletId, decimal amount, TopUpMethod method, Guid? agentId, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        Reference = $"TU-{now.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}-{RandomNumberGenerator.GetHexString(10)}",
        WalletId = walletId,
        Amount = amount,
        Method = method,
        AgentId = agentId,
        CreatedAt = now,
    };
}

public enum TopUpMethod
{
    Card,
    AgentCash,
}
