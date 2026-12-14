using System.Globalization;
using PayLink.SharedKernel.Results;

namespace PayLink.Modules.Accounts.Domain;

/// <summary>The Accounts module's error codes, as named in the requirements (E1, D-08, D-18).</summary>
public static class AccountErrors
{
    public static readonly Error PhoneAlreadyRegistered =
        Error.Conflict("PHONE_ALREADY_REGISTERED", "This phone number is already registered.");

    public static readonly Error InvalidCredentials =
        Error.Unauthorized("INVALID_CREDENTIALS", "The phone number or password is wrong.");

    public static readonly Error UserNotFound = Error.NotFound("USER_NOT_FOUND", "There is no such user.");

    public static readonly Error CustomerNotFound =
        Error.NotFound("CUSTOMER_NOT_FOUND", "No customer is registered with this phone number or id.");

    public static readonly Error WalletNotFound = Error.NotFound("WALLET_NOT_FOUND", "This user has no wallet.");

    public static readonly Error AlreadyVerified = Error.Conflict("ALREADY_VERIFIED", "The customer is already verified.");

    public static readonly Error AccountBlocked =
        new("ACCOUNT_BLOCKED", "The account is blocked. Please contact customer support.");

    public static readonly Error AlreadyBlocked = Error.Conflict("ALREADY_BLOCKED", "The account is already blocked.");

    public static readonly Error NotBlocked = Error.Conflict("NOT_BLOCKED", "The account is not blocked.");

    public static readonly Error CannotBlockStaff =
        Error.Conflict("CANNOT_BLOCK_STAFF", "Only customer and agent accounts can be blocked.");

    public static readonly Error InsufficientFunds =
        new("INSUFFICIENT_FUNDS", "The available balance is too low for this amount.");

    public static readonly Error IdempotencyKeyMissing = new(
        "IDEMPOTENCY_KEY_MISSING",
        "Send an Idempotency-Key header with every request that moves money.",
        ErrorKind.Validation);

    public static readonly Error IdempotencyKeyReused = Error.Conflict(
        "IDEMPOTENCY_KEY_REUSED",
        "This Idempotency-Key was already used for a different request.");

    public static readonly Error HoldNotFound = Error.NotFound("HOLD_NOT_FOUND", "There is no hold for this payment.");

    public static readonly Error HoldMismatch =
        Error.Conflict("HOLD_MISMATCH", "This payment already has a hold with a different wallet or amount.");

    public static readonly Error HoldAlreadyReleased =
        Error.Conflict("HOLD_ALREADY_RELEASED", "The hold was released; it can no longer be captured.");

    public static readonly Error HoldAlreadyCaptured =
        Error.Conflict("HOLD_ALREADY_CAPTURED", "The hold was captured; it can no longer be released.");

    public static Error TopUpBelowMin(decimal min) =>
        new("TOPUP_BELOW_MIN", $"A top-up must be at least {Pounds(min)} EGP.");

    public static Error TopUpAboveMax(decimal max) =>
        new("TOPUP_ABOVE_MAX", $"A top-up can be at most {Pounds(max)} EGP.");

    private static string Pounds(decimal amount) => amount.ToString("#,0.##", CultureInfo.InvariantCulture);
}
