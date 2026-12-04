using System.Data.Common;

namespace TramaSql;

// Keep the write lock and rollback semantics of SQLite's non-deferred transaction,
// without reparsing BEGIN and COMMIT for every autonomous single-row operation.
internal sealed class SqliteAtomicWrite : IDisposable
{
    private readonly DbCommand _begin;
    private readonly DbCommand _commit;

    internal SqliteAtomicWrite(DbConnection connection)
    {
        _begin = CreateCommand(connection);
        _begin.CommandText = "BEGIN IMMEDIATE";
        _commit = CreateCommand(connection);
        _commit.CommandText = "COMMIT";
    }

    // SqliteConnection.CreateCommand snapshots DefaultTimeout. A factory command
    // with no explicit timeout continues to read the current connection setting.
    internal static DbCommand CreateCommand(DbConnection connection)
    {
        var command = DbProviderFactories.GetFactory(connection)!.CreateCommand()!;
        command.Connection = connection;
        return command;
    }

    internal int Execute(DbCommand command, CancellationToken token)
    {
        // A failed BEGIN must never roll back a transaction opened by someone else.
        _begin.ExecuteNonQuery();
        try
        {
            token.ThrowIfCancellationRequested();
            int count = command.ExecuteNonQuery();
            token.ThrowIfCancellationRequested();
            _commit.ExecuteNonQuery();
            return count;
        }
        catch (Exception error)
        {
            try
            {
                using var rollback = command.Connection!.CreateCommand();
                rollback.CommandText = "ROLLBACK";
                rollback.ExecuteNonQuery();
            }
            catch (Exception rollback) { error.Data["TramaSql.RollbackError"] = rollback; }
            throw;
        }
    }

    public void Dispose()
    {
        _begin.Dispose();
        _commit.Dispose();
    }
}
