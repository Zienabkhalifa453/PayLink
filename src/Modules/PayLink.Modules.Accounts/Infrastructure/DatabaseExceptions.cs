using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace PayLink.Modules.Accounts.Infrastructure;

internal static class DatabaseExceptions
{
    /// <summary>A unique index refused the row: someone else got there first (same phone, same idempotency key...).</summary>
    public static bool IsUniqueViolation(this DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
