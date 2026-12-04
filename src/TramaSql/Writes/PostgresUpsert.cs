using System.Data.Common;

namespace TramaSql;

internal static class PostgresUpsert
{
    internal static readonly string Savepoint = "ts_" + Guid.NewGuid().ToString("N");
    private static readonly HashSet<string> Prepared = new(StringComparer.Ordinal);

    // Npgsql retains explicit preparations on the physical connector even after
    // Dispose. Bound the set of SQL texts across pools and dynamically named tables.
    private static bool Admit(DbCommand command)
    {
        string text = command.CommandText;
        if (text.Length > 8192 || command.Connection!.ConnectionString.Contains("Multiplexing", StringComparison.OrdinalIgnoreCase))
            return false;
        lock (Prepared)
            return Prepared.Contains(text) || (Prepared.Count < 64 && Prepared.Add(text));
    }

    internal static async ValueTask<int> Execute(DbCommand command, bool repeated, bool asyncIO, CancellationToken token)
    {
        var tx = command.Transaction;
        bool preparing = false;
        try
        {
            if (repeated && Admit(command))
            {
                // Parse errors during Prepare precede the savepoint in CommandText.
                tx?.Save(Savepoint);
                preparing = true;
                if (asyncIO) await command.PrepareAsync(token).ConfigureAwait(false);
                else command.Prepare();
                if (tx != null)
                {
                    if (asyncIO) await tx.ReleaseAsync(Savepoint, CancellationToken.None).ConfigureAwait(false);
                    else tx.Release(Savepoint);
                }
                preparing = false;
            }
            return asyncIO ? await command.ExecuteNonQueryAsync(token).ConfigureAwait(false) : command.ExecuteNonQuery();
        }
        // A local binding failure can precede SAVEPOINT. Rolling back a missing
        // savepoint would abort the transaction. Recover server failures only.
        catch (Exception error) when (tx != null && (preparing ||
            error is DbException { SqlState: not null } || error.InnerException is DbException { SqlState: not null }))
        {
            // Leave earlier writes intact, even if cancellation caused this failure.
            try
            {
                if (asyncIO)
                {
                    await tx.RollbackAsync(Savepoint, CancellationToken.None).ConfigureAwait(false);
                    await tx.ReleaseAsync(Savepoint, CancellationToken.None).ConfigureAwait(false);
                }
                else
                {
                    tx.Rollback(Savepoint);
                    tx.Release(Savepoint);
                }
            }
            catch (Exception recovery) { error.Data["TramaSql.RollbackError"] = recovery; }
            throw;
        }
    }
}
