using System.Buffers.Binary;
using System.Data;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Eyadty_API.Data;

internal sealed class DatabaseBusyException() : TimeoutException("Database changes are temporarily busy.");

internal static class DatabaseLock
{
    public static async Task AcquireAsync(ApplicationDbContext context, string resource,
        CancellationToken cancellationToken = default, int timeoutMilliseconds = 15000)
    {
        if (context.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Application locks require an active transaction.");

        if (context.Database.IsSqlServer())
        {
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock @Resource = {resource},
                    @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = {timeoutMilliseconds};
                IF @result < 0 THROW 51000, 'Database changes are temporarily busy.', 1;
                """, cancellationToken);
            return;
        }
        if (!context.Database.IsNpgsql())
            throw new NotSupportedException("Unsupported database provider.");

        // Stable across processes and restarts. Transaction-scoped locks also work with Neon pooling.
        var key = BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes(resource)));
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.Transaction = context.Database.CurrentTransaction.GetDbTransaction();
        command.CommandText = "SELECT pg_try_advisory_xact_lock(@resource)";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "resource";
        parameter.DbType = DbType.Int64;
        parameter.Value = key;
        command.Parameters.Add(parameter);
        var timer = Stopwatch.StartNew();
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await command.ExecuteScalarAsync(cancellationToken) is true) return;
            if (timer.ElapsedMilliseconds >= timeoutMilliseconds) break;
            await Task.Delay(100, cancellationToken);
        } while (true);
        throw new DatabaseBusyException();
    }
}
