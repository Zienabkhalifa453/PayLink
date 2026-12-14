using PayLink.Contracts.Accounts;
using PayLink.Modules.Accounts.Domain;

namespace PayLink.Modules.Accounts.Application;

// Requests: every field is nullable so a missing field becomes VALIDATION_ERROR naming it (US-1.01 AC3),
// not a framework error.

public sealed record RegisterCustomerRequest(string? Phone, string? Name, string? Password);

public sealed record CreateAgentRequest(string? Phone, string? Name, string? Password, string? ShopName);

public sealed record LoginRequest(string? Phone, string? Password);

/// <summary>Why a staff member acts; stored in the audit record (D-22).</summary>
public sealed record ReasonRequest(string? Reason);

public sealed record CardTopUpRequest(decimal Amount);

public sealed record AgentTopUpRequest(string? CustomerPhone, decimal Amount);

/// <summary>Positive credits the wallet, negative debits it.</summary>
public sealed record AdjustmentRequest(decimal Amount, string? Reason);

// Responses

public sealed record LoginResponse(string AccessToken, DateTimeOffset ExpiresAt, Guid UserId, string Role);

public sealed record UserProfile(
    Guid Id,
    string Phone,
    string Name,
    string Role,
    VerificationLevel? VerificationLevel,
    string? ShopName,
    bool Blocked,
    DateTimeOffset CreatedAt)
{
    public static UserProfile From(User user, bool blocked) => new(
        user.Id, user.Phone, user.Name, user.Role, user.VerificationLevel, user.ShopName, blocked, user.CreatedAt);
}

public sealed record WalletBalance(Guid UserId, decimal Available, decimal Held, string Currency);

public sealed record LedgerLine(
    string Reference,
    LedgerEntryType Type,
    BalanceBucket Bucket,
    decimal Amount,
    Guid? PaymentId,
    DateTimeOffset CreatedAt);

/// <param name="AvailableAfter">The wallet's available balance right after this top-up.</param>
public sealed record TopUpReceipt(
    Guid TopUpId,
    string Reference,
    Guid UserId,
    decimal Amount,
    TopUpMethod Method,
    decimal AvailableAfter,
    DateTimeOffset CreatedAt);

public sealed record AdjustmentReceipt(string Reference, Guid UserId, decimal Amount, decimal AvailableAfter, DateTimeOffset CreatedAt);

public sealed record AuditLine(
    Guid Id,
    Guid? ActorId,
    string Action,
    Guid? SubjectId,
    string Reason,
    string? Details,
    DateTimeOffset At);
