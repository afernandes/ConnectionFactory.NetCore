using System.Data.Common;

namespace TramaSql.Tests;

internal sealed class TransactionStateProbe(Func<DbTransaction, DbConnection, DbCommand?, bool> inspect)
    : ITransactionStateInspector
{
    public bool IsActive(DbTransaction transaction, DbConnection connection, DbCommand? command) =>
        inspect(transaction, connection, command);
}
