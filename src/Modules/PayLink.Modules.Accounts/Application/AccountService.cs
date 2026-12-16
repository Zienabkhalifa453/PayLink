using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PayLink.Modules.Accounts.Domain;
using PayLink.Modules.Accounts.Infrastructure;
using PayLink.SharedKernel.Results;
using PayLink.SharedKernel.Security;

namespace PayLink.Modules.Accounts.Application;

/// <summary>Registration, login and the staff actions on accounts (FR-1, FR-2, FR-21, FR-25).</summary>
public sealed class AccountService(AccountsDbContext db, IAccessTokenIssuer tokens, TimeProvider clock)
{
    private const int MinPasswordLength = 8;

    private static readonly PasswordHasher<User> _passwords = new();

    /// <summary>FR-1: a new customer gets a BASIC account and an empty wallet.</summary>
    public async Task<Result<UserProfile>> RegisterCustomerAsync(RegisterCustomerRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (ValidateNewUser(request.Phone, request.Name, request.Password) is { } invalid)
        {
            return invalid;
        }

        return await CreateUserAsync(request.Phone!, request.Name!.Trim(), request.Password!, Roles.Customer, null, null, ct);
    }

    /// <summary>An admin opens an agent account (FR-17); the agent tops up its own wallet by card.</summary>
    public async Task<Result<UserProfile>> CreateAgentAsync(Guid adminId, CreateAgentRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (ValidateNewUser(request.Phone, request.Name, request.Password) is { } invalid)
        {
            return invalid;
        }

        if (string.IsNullOrWhiteSpace(request.ShopName))
        {
            return Error.Validation("shopName is required.");
        }

        return await CreateUserAsync(
            request.Phone!, request.Name!.Trim(), request.Password!, Roles.Agent, request.ShopName.Trim(), adminId, ct);
    }

    /// <summary>Creates a configured user at startup unless the phone is taken. Returns true if it was created.</summary>
    public async Task<bool> SeedUserAsync(SeedUserOptions seed, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(seed);
        if (!Roles.IsKnown(seed.Role) || await db.Users.AnyAsync(u => u.Phone == seed.Phone, ct))
        {
            return false;
        }

        var result = await CreateUserAsync(seed.Phone, seed.Name, seed.Password, seed.Role, seed.ShopName, null, ct);
        return result.IsSuccess;
    }

    public async Task<Result<LoginResponse>> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Phone) || string.IsNullOrEmpty(request.Password))
        {
            return Error.Validation("phone and password are required.");
        }

        var phone = request.Phone.Trim();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Phone == phone, ct);
        if (user is null || _passwords.VerifyHashedPassword(user, user.PasswordHash, request.Password) == PasswordVerificationResult.Failed)
        {
            return AccountErrors.InvalidCredentials;
        }

        // A blocked user may still log in and see the balance (D-18).
        var token = tokens.Issue(user.Id, user.Role, user.Name);
        return new LoginResponse(token.Token, token.ExpiresAt, user.Id, user.Role);
    }

    public async Task<Result<UserProfile>> GetProfileAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        return user is null ? AccountErrors.UserNotFound : UserProfile.From(user, await IsBlockedAsync(userId, ct));
    }

    /// <summary>Support search by phone number.</summary>
    public async Task<Result<UserProfile>> FindByPhoneAsync(string? phone, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return Error.Validation("phone is required.");
        }

        var trimmed = phone.Trim();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Phone == trimmed, ct);
        return user is null ? AccountErrors.UserNotFound : UserProfile.From(user, await IsBlockedAsync(user.Id, ct));
    }

    /// <summary>FR-2, D-16: an admin upgrades a BASIC customer to VERIFIED, with an audit record.</summary>
    public async Task<Result<UserProfile>> VerifyAsync(Guid adminId, Guid customerId, ReasonRequest request, CancellationToken ct)
    {
        if (Reason(request) is not { } reason)
        {
            return Error.Validation("reason is required.");
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == customerId, ct);
        if (user is null)
        {
            return AccountErrors.CustomerNotFound;
        }

        var verified = user.Verify();
        if (verified.IsFailure)
        {
            return verified.Error;
        }

        db.AuditRecords.Add(AuditRecord.Create(adminId, "CUSTOMER_VERIFIED", user.Id, reason, null, clock.GetUtcNow()));
        await db.SaveChangesAsync(ct);
        return UserProfile.From(user, await IsBlockedAsync(user.Id, ct));
    }

    /// <summary>FR-21: support blocks an account. New payments and top-ups stop; in-flight payments go on (D-18).</summary>
    public async Task<Result<UserProfile>> BlockAsync(Guid staffId, Guid userId, ReasonRequest request, CancellationToken ct)
    {
        if (Reason(request) is not { } reason)
        {
            return Error.Validation("reason is required.");
        }

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
        {
            return AccountErrors.UserNotFound;
        }

        if (!user.HasWallet)
        {
            return AccountErrors.CannotBlockStaff;
        }

        if (await IsBlockedAsync(userId, ct))
        {
            return AccountErrors.AlreadyBlocked;
        }

        var now = clock.GetUtcNow();
        db.AccountBlocks.Add(AccountBlock.Place(userId, staffId, reason, now));
        db.AuditRecords.Add(AuditRecord.Create(staffId, "ACCOUNT_BLOCKED", userId, reason, null, now));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            return AccountErrors.AlreadyBlocked;
        }

        return UserProfile.From(user, blocked: true);
    }

    public async Task<Result<UserProfile>> UnblockAsync(Guid staffId, Guid userId, ReasonRequest request, CancellationToken ct)
    {
        if (Reason(request) is not { } reason)
        {
            return Error.Validation("reason is required.");
        }

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
        {
            return AccountErrors.UserNotFound;
        }

        var block = await db.AccountBlocks.FirstOrDefaultAsync(b => b.UserId == userId && b.LiftedAt == null, ct);
        if (block is null)
        {
            return AccountErrors.NotBlocked;
        }

        var now = clock.GetUtcNow();
        block.Lift(staffId, reason, now);
        db.AuditRecords.Add(AuditRecord.Create(staffId, "ACCOUNT_UNBLOCKED", userId, reason, null, now));
        await db.SaveChangesAsync(ct);
        return UserProfile.From(user, blocked: false);
    }

    /// <summary>FR-25: the audit trail, newest first, optionally for one user.</summary>
    public async Task<IReadOnlyList<AuditLine>> GetAuditAsync(Guid? subjectId, int take, CancellationToken ct)
    {
        var query = db.AuditRecords.AsNoTracking();
        if (subjectId is { } subject)
        {
            query = query.Where(a => a.SubjectId == subject);
        }

        return await query
            .OrderByDescending(a => a.At)
            .Take(Math.Clamp(take, 1, 200))
            .Select(a => new AuditLine(a.Id, a.ActorId, a.Action, a.SubjectId, a.Reason, a.Details, a.At))
            .ToListAsync(ct);
    }

    private async Task<bool> IsBlockedAsync(Guid userId, CancellationToken ct) =>
        await db.AccountBlocks.AnyAsync(b => b.UserId == userId && b.LiftedAt == null, ct);

    private async Task<Result<UserProfile>> CreateUserAsync(
        string phone, string name, string password, string role, string? shopName, Guid? createdBy, CancellationToken ct)
    {
        phone = phone.Trim();
        if (await db.Users.AnyAsync(u => u.Phone == phone, ct))
        {
            return AccountErrors.PhoneAlreadyRegistered;
        }

        var now = clock.GetUtcNow();
        var user = User.Create(phone, name, role, now, shopName);
        user.SetPasswordHash(_passwords.HashPassword(user, password));
        db.Users.Add(user);

        if (user.HasWallet)
        {
            db.Wallets.Add(Wallet.For(user.Id, now));
        }

        if (createdBy is not null)
        {
            db.AuditRecords.Add(AuditRecord.Create(createdBy, $"{role}_CREATED", user.Id, "Account opened by an admin.", null, now));
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            // Two registrations with the same phone at the same moment: the unique index lets only one in.
            return AccountErrors.PhoneAlreadyRegistered;
        }

        return UserProfile.From(user, blocked: false);
    }

    /// <summary>D-36: phone, name and password are required. The first problem found is named.</summary>
    private static Error? ValidateNewUser(string? phone, string? name, string? password)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return Error.Validation("phone is required.");
        }

        if (!PhoneNumber.IsValid(phone.Trim()))
        {
            return Error.Validation($"phone must be an Egyptian mobile number like {PhoneNumber.Example}.");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return Error.Validation("name is required.");
        }

        if (string.IsNullOrEmpty(password))
        {
            return Error.Validation("password is required.");
        }

        return password.Length < MinPasswordLength
            ? Error.Validation($"password must have at least {MinPasswordLength} characters.")
            : null;
    }

    private static string? Reason(ReasonRequest? request) =>
        string.IsNullOrWhiteSpace(request?.Reason) ? null : request.Reason.Trim();
}
