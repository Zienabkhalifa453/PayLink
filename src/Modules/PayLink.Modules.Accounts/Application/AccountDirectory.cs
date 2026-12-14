using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Accounts;
using PayLink.Modules.Accounts.Infrastructure;

namespace PayLink.Modules.Accounts.Application;

/// <summary>Answers other modules' questions about a user, through <see cref="IAccountDirectory"/>.</summary>
internal sealed class AccountDirectory(AccountsDbContext db) : IAccountDirectory
{
    public async Task<AccountStanding?> FindAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return null;
        }

        var blocked = await db.AccountBlocks.AnyAsync(b => b.UserId == userId && b.LiftedAt == null, cancellationToken);
        return new AccountStanding(
            user.Id, user.Role, user.Name, user.Phone, user.VerificationLevel ?? VerificationLevel.Basic, blocked);
    }
}
