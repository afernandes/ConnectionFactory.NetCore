using System.Data;
using System.Data.Common;
using System.Runtime.CompilerServices;

namespace TramaSql;

/// <summary>One idle DML command per connection and execution form.</summary>
internal sealed class PreparedUpsert
{
    private static readonly ConditionalWeakTable<DbConnection, PreparedUpsert> Cache = new();
    private static readonly ConditionalWeakTable<DbConnection, PreparedUpsert> Protected = new();
    internal bool PrepareOnReuse { get; set; }
    private DbCommand? _idle;
    private string? _database;
    private SqliteAtomicWrite? _sqlite;

    private PreparedUpsert(DbConnection connection) => connection.StateChange += OnStateChange;

    internal static PreparedUpsert For(DbConnection connection, bool transactional) =>
        (transactional ? Protected : Cache).GetValue(connection, static db => new PreparedUpsert(db));

    private void OnStateChange(object? sender, StateChangeEventArgs e)
    {
        if (e.CurrentState is ConnectionState.Closed or ConnectionState.Broken)
        {
            Interlocked.Exchange(ref _idle, null)?.Dispose();
            Interlocked.Exchange(ref _sqlite, null)?.Dispose();
        }
    }

    internal int ExecuteSqlite(DbCommand command, CancellationToken token)
    {
        var scope = Interlocked.Exchange(ref _sqlite, null) ?? new SqliteAtomicWrite(command.Connection!);
        try
        {
            int count = scope.Execute(command, token);
            Interlocked.Exchange(ref _sqlite, scope)?.Dispose();
            return count;
        }
        catch
        {
            scope.Dispose();
            throw;
        }
    }

    internal DbCommand Rent(DbConnection connection, string sql, bool sqlite)
    {
        var command = Interlocked.Exchange(ref _idle, null);
        if (command != null && ReferenceEquals(command.CommandText, sql) && _database == connection.Database)
            return command;
        command?.Dispose();
        PrepareOnReuse = false;
        _database = connection.Database;
        return sqlite ? SqliteAtomicWrite.CreateCommand(connection) : connection.CreateCommand();
    }

    internal void Return(DbCommand command)
    {
        command.Transaction = null;
        var parameters = command.Parameters;
        for (int i = 0; i < parameters.Count; i++) parameters[i].Value = DBNull.Value;
        Interlocked.Exchange(ref _idle, command)?.Dispose();
    }

    internal static DbType? TypeOf(Type type) =>
        type == typeof(int) ? DbType.Int32 : type == typeof(long) ? DbType.Int64 :
        type == typeof(short) ? DbType.Int16 : type == typeof(bool) ? DbType.Boolean :
        type == typeof(Guid) ? DbType.Guid : null;
}
