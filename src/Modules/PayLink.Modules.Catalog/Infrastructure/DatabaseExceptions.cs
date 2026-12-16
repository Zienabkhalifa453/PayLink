using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace PayLink.Modules.Catalog.Infrastructure;

internal static class DatabaseExceptions
{
    /// <summary>A unique index refused the row: someone else got there first (same biller code...).</summary>
    public static bool IsUniqueViolation(this DbUpdateException exception) =>
        exception.InnerException is MySqlException { ErrorCode: MySqlErrorCode.DuplicateKeyEntry };
}
