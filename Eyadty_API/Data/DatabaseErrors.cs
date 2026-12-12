using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Eyadty_API.Data;

internal static class DatabaseErrors
{
    public static bool IsBusy(Exception exception) => exception is DatabaseBusyException
        or SqlException { Number: 51000 }
        or PostgresException { SqlState: PostgresErrorCodes.LockNotAvailable
            or PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected };

    public static bool IsUniqueViolation(DbUpdateException exception) => exception.InnerException is
        SqlException { Number: 2601 or 2627 }
        or PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    public static bool IsForeignKeyViolation(DbUpdateException exception) => exception.InnerException is
        SqlException { Number: 547 }
        or PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation };
}
