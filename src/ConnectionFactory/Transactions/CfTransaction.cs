using System.Data.Common;

namespace ConnectionFactory;

/// <summary>Compatibility wrapper over the session's local transaction.</summary>
public class CfTransaction : IDisposable, IAsyncDisposable
{
    private readonly DbTransaction _transaction;

    internal CfTransaction(DbTransaction transaction) => _transaction = transaction;

    public void Commit() => _transaction.Commit();

    public Task CommitAsync(CancellationToken cancellationToken = default) =>
        _transaction.CommitAsync(cancellationToken);

    public void Rollback() => _transaction.Rollback();

    public Task RollbackAsync(CancellationToken cancellationToken = default) =>
        _transaction.RollbackAsync(cancellationToken);

    public void Dispose() => _transaction.Dispose();

    public ValueTask DisposeAsync() => _transaction.DisposeAsync();
}
