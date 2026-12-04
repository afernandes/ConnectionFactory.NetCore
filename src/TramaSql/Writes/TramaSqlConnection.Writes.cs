namespace TramaSql;

public partial class TramaSqlConnection : IWriteSession
{
    Task<WriteResult> IWriteSession.ExecuteBatchAsync(IAsyncEnumerable<Sql> commands, WriteOptions? options, CancellationToken cancellationToken) =>
        WritePipeline<Sql>.Run(this, null, null, null, commands, options, true, cancellationToken);

    WriteResult IWriteSession.ExecuteBatch(IEnumerable<Sql> commands, WriteOptions? options) =>
        WritePipeline<Sql>.Run(this, null, null, commands, null, options, false, default).GetAwaiter().GetResult();

    Task<WriteResult> IWriteSession.ExecuteBatchAsync(IEnumerable<Sql> commands, WriteOptions? options, CancellationToken cancellationToken) =>
        WritePipeline<Sql>.Run(this, null, null, commands, null, options, true, cancellationToken);

    WriteResult IWriteSession.Write<T>(BulkOperation operation, BulkMap<T> map, IEnumerable<T> items, WriteOptions? options) =>
        WriteRows(operation, map, items, options, false, default).GetAwaiter().GetResult();

    Task<WriteResult> IWriteSession.WriteAsync<T>(BulkOperation operation, BulkMap<T> map, IEnumerable<T> items,
        WriteOptions? options, CancellationToken cancellationToken) =>
        WriteRows(operation, map, items, options, true, cancellationToken).AsTask();

    private ValueTask<WriteResult> WriteRows<T>(BulkOperation operation, BulkMap<T> map, IEnumerable<T> items,
        WriteOptions? options, bool asyncIO, CancellationToken token)
    {
        // Arrays have a stable cardinality and no iterator callbacks after the write.
        if (operation == BulkOperation.Upsert && items is T[] { Length: 1 } rows && CanUpsertOne(map, options))
            return SingleUpsert.Run(this, map, rows[0], options, asyncIO, token);
        return new(WritePipeline<T>.Run(this, operation, map, items, null, options, asyncIO, token));
    }

    internal bool CanUpsertOne<T>(BulkMap<T> map, WriteOptions? options) =>
        (Provider.IsSqlServer || (Connection.GetType().FullName is "Microsoft.Data.Sqlite.SqliteConnection" or "Npgsql.NpgsqlConnection" &&
            Options.Converters == null && Options.TransactionStateInspector == null && options?.CommandTimeout == null)) &&
        Dialect == Provider.Dialect && map is { ReturnedColumn: null } &&
        (options == null || options is { Strategy: WriteStrategy.Auto, ValidateSchema: false, RequireOneRow: false }) &&
        Options.ConfigureCommand == null && Options.ParameterFactory == null;

    Task<WriteResult> IWriteSession.WriteAsync<T>(BulkOperation operation, BulkMap<T> map, IAsyncEnumerable<T> items,
        WriteOptions? options, CancellationToken cancellationToken) =>
        WritePipeline<T>.Run(this, operation, map, null, items, options, true, cancellationToken);
}
