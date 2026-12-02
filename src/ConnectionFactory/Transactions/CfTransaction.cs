using System.Data.Common;

namespace ConnectionFactory;

public class CfTransaction : IDisposable
{
    private readonly DbTransaction _transaction;

    internal CfTransaction(DbTransaction transaction) => _transaction = transaction;

    public void Commit() => _transaction.Commit();
    public void Dispose() => _transaction.Dispose();
}
