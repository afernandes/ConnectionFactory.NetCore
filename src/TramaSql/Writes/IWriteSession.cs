namespace TramaSql;

/// <summary>Optional capability for ordered transactional writes.</summary>
public interface IWriteSession
{
    WriteResult ExecuteBatch(IEnumerable<Sql> commands, WriteOptions? options);
    Task<WriteResult> ExecuteBatchAsync(IEnumerable<Sql> commands, WriteOptions? options, CancellationToken cancellationToken);
    Task<WriteResult> ExecuteBatchAsync(IAsyncEnumerable<Sql> commands, WriteOptions? options, CancellationToken cancellationToken);
    WriteResult Write<T>(BulkOperation operation, BulkMap<T> map, IEnumerable<T> items, WriteOptions? options);
    Task<WriteResult> WriteAsync<T>(BulkOperation operation, BulkMap<T> map, IEnumerable<T> items,
        WriteOptions? options, CancellationToken cancellationToken);
    Task<WriteResult> WriteAsync<T>(BulkOperation operation, BulkMap<T> map, IAsyncEnumerable<T> items,
        WriteOptions? options, CancellationToken cancellationToken);
}
