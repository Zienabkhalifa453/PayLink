using PayLink.Contracts.Accounts;
using PayLink.SharedKernel.Results;
using PayLink.SharedKernel.Security;

namespace PayLink.Modules.Accounts.Domain;

/// <summary>
/// Anyone who logs in: a customer, an agent (shop with a terminal), a support employee or an admin (D-21).
/// Customers start BASIC (FR-1) and an admin may upgrade them to VERIFIED (FR-2, D-16).
/// </summary>
public sealed class User
{
    private User()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Egyptian mobile number, the login name, e.g. 01012345678. Unique.</summary>
    public string Phone { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string PasswordHash { get; private set; } = string.Empty;

    /// <summary>One of <see cref="Roles"/>.</summary>
    public string Role { get; private set; } = string.Empty;

    /// <summary>Customers only; null for agents and staff.</summary>
    public VerificationLevel? VerificationLevel { get; private set; }

    /// <summary>Agents only.</summary>
    public string? ShopName { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Customers and agents hold money; staff do not.</summary>
    public bool HasWallet => Role is Roles.Customer or Roles.Agent;

    public static User Create(string phone, string name, string role, DateTimeOffset now, string? shopName = null) => new()
    {
        Id = Guid.NewGuid(),
        Phone = phone,
        Name = name,
        Role = role,
        VerificationLevel = role == Roles.Customer ? Contracts.Accounts.VerificationLevel.Basic : null,
        ShopName = role == Roles.Agent ? shopName : null,
        CreatedAt = now,
    };

    public void SetPasswordHash(string passwordHash) => PasswordHash = passwordHash;

    /// <summary>BASIC → VERIFIED (FR-2). Raises the daily limit only; the single-payment range stays (D-02).</summary>
    public Result Verify()
    {
        if (Role != Roles.Customer)
        {
            return Result.Failure(AccountErrors.CustomerNotFound);
        }

        if (VerificationLevel == Contracts.Accounts.VerificationLevel.Verified)
        {
            return Result.Failure(AccountErrors.AlreadyVerified);
        }

        VerificationLevel = Contracts.Accounts.VerificationLevel.Verified;
        return Result.Success();
    }
}
