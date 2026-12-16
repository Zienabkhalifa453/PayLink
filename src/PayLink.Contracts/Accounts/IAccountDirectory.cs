namespace PayLink.Contracts.Accounts;

/// <summary>
/// Read-only facts about a user that other modules need: Payments and Fraud check the
/// customer's verification level and manual block (FR-18, FR-21), Notifications needs the phone.
/// Implemented by the Accounts module.
/// </summary>
public interface IAccountDirectory
{
    /// <summary>The user, or null if there is no such user.</summary>
    Task<AccountStanding?> FindAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>The user with this phone number, or null (an agent pays only for registered customers, D-06).</summary>
    Task<AccountStanding?> FindByPhoneAsync(string phone, CancellationToken cancellationToken = default);
}

/// <param name="Role">One of the D-21 roles: CUSTOMER, AGENT, SUPPORT, ADMIN.</param>
/// <param name="Blocked">A support employee blocked the account (MANUAL block, FR-21). Velocity blocks are the Fraud module's.</param>
public sealed record AccountStanding(
    Guid UserId,
    string Role,
    string Name,
    string Phone,
    VerificationLevel VerificationLevel,
    bool Blocked);
