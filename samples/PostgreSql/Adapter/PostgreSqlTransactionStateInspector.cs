using System.Data.Common;
using ConnectionFactory;
using Npgsql;

namespace PostgreSqlSample.Adapter;

internal sealed class PostgreSqlTransactionStateInspector : ITransactionStateInspector
{
    public bool IsActive(DbTransaction transaction, DbConnection connection, DbCommand? command)
    {
        if (transaction is not NpgsqlTransaction postgres) return false;
        try
        {
            // The connection may remain attached after commit. Npgsql checks completion in this getter.
            _ = postgres.IsolationLevel;
            return ReferenceEquals(postgres.Connection, connection);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
