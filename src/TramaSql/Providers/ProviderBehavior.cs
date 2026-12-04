using System.Data.Common;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;

namespace TramaSql;

internal sealed class ProviderBehavior(ISqlDialect dialect) : ITransactionStateInspector
{
    private static readonly ProviderBehavior Default = new(GenericDialect.Instance);
    private static readonly ProviderBehavior Postgres = new(GenericDialect.Instance);
    private static readonly ProviderBehavior Sqlite = new(SqliteDialect.Instance);
    private static readonly ProviderBehavior SqlServer = new(SqlServerDialect.Instance);
    private static readonly ProviderBehavior Oracle = new(new ProviderDialect(":", "(SELECT NULL FROM DUAL WHERE 1=0)"));
    private static readonly ProviderBehavior Firebird = new(new ProviderDialect("@", "(SELECT NULL FROM RDB$DATABASE WHERE 1=0)"));
    private static readonly ProviderBehavior Compact = new(new ProviderDialect("@", "(SELECT NULL FROM INFORMATION_SCHEMA.TABLES WHERE 1=0)"));
    private static readonly ProviderBehavior DuckDB = new(new ProviderDialect("$", null));
    private static readonly ConditionalWeakTable<Type, ProviderBehavior> Connections = new();
    private static readonly ConditionalWeakTable<Type, Action<DbCommand>> OracleCommands = new();

    internal ISqlDialect Dialect => dialect;
    internal bool IsPostgres => this == Postgres;
    internal bool IsSqlServer => this == SqlServer;

    internal static ProviderBehavior For(DbConnection connection) =>
        Connections.GetValue(connection.GetType(), static type =>
        {
            for (var current = type; current != null && current != typeof(DbConnection); current = current.BaseType)
            {
                switch (current.FullName)
                {
                    case "Npgsql.NpgsqlConnection": return Postgres;
                    case "Oracle.ManagedDataAccess.Client.OracleConnection": return Oracle;
                    case "FirebirdSql.Data.FirebirdClient.FbConnection": return Firebird;
                    case "System.Data.SqlServerCe.SqlCeConnection": return Compact;
                    case "DuckDB.NET.Data.DuckDBConnection": return DuckDB;
                    case "Microsoft.Data.Sqlite.SqliteConnection": return Sqlite;
                    case "Microsoft.Data.SqlClient.SqlConnection":
                    case "System.Data.SqlClient.SqlConnection": return SqlServer;
                }
            }
            return Default;
        });

    internal void ConfigureCommand(DbCommand command)
    {
        if (this == Oracle)
            OracleCommands.GetValue(command.GetType(), static type =>
            {
                var cmd = Expression.Parameter(typeof(DbCommand));
                var property = Expression.Property(Expression.Convert(cmd, type), "BindByName");
                return Expression.Lambda<Action<DbCommand>>(
                    Expression.Assign(property, Expression.Constant(true)), cmd).Compile();
            })(command);
    }

    public bool IsActive(DbTransaction transaction, DbConnection connection, DbCommand? command)
    {
        if (this == DuckDB || this == Compact)
        {
            if (command != null) return IsActiveOnCommand(transaction, command);
            using var probe = connection.CreateCommand();
            return IsActiveOnCommand(transaction, probe);
        }
        if (IsPostgres)
        {
            // Npgsql retains Connection after commit/rollback but IsolationLevel checks readiness.
            try { _ = transaction.IsolationLevel; }
            catch (InvalidOperationException) { return false; }
        }
        try { return ReferenceEquals(transaction.Connection, connection); }
        catch (ObjectDisposedException) { return false; }
    }

    private bool IsActiveOnCommand(DbTransaction transaction, DbCommand command)
    {
        // DuckDB stamps each new command with its current transaction.
        if (this == DuckDB) return ReferenceEquals(command.Transaction, transaction);

        // SQL CE retains Connection and IsolationLevel after completion. The setter on
        // a fresh command for the same connection rejects a finished transaction.
        try { command.Transaction = transaction; return true; }
        catch (InvalidOperationException) { return false; }
    }
}
