namespace TramaSql;

public static class WriteExtensions
{
    public static Task<WriteResult> ExecuteBatchAsync(this ITramaSqlConnection session, IAsyncEnumerable<Sql> commands,
        WriteOptions? options = null, CancellationToken cancellationToken = default) =>
        Writes(session).ExecuteBatchAsync(commands, options, cancellationToken);

    private static IWriteSession Writes(ITramaSqlConnection session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session as IWriteSession ?? throw new NotSupportedException("This session does not implement IWriteSession.");
    }

    private static IEnumerable<Sql> Statements<T>(string sql, IEnumerable<T> items)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        ArgumentNullException.ThrowIfNull(items);
        return items.Select(item => Sql.Text(sql, item));
    }

    public static WriteResult ExecuteBatch(this ITramaSqlConnection session, IEnumerable<Sql> commands,
        WriteOptions? options = null) =>
        Writes(session).ExecuteBatch(commands, options);

    public static WriteResult ExecuteBatch<T>(this ITramaSqlConnection session, string sql, IEnumerable<T> items,
        WriteOptions? options = null) =>
        Writes(session).ExecuteBatch(Statements(sql, items), options);

    public static WriteResult Upsert<T>(this ITramaSqlConnection session, BulkMap<T> map, T item,
        WriteOptions? options = null) =>
        DirectUpsert(session, map, options) is { } db
            ? SingleUpsert.Run(db, map, item, options, false, default).GetAwaiter().GetResult()
            : Writes(session).Write(BulkOperation.Upsert, map, new[] { item }, options);

    // Derived sessions can reimplement IWriteSession. Preserve their dispatch.
    private static TramaSqlConnection? DirectUpsert<T>(ITramaSqlConnection session, BulkMap<T> map, WriteOptions? options) =>
        session is TramaSqlConnection db && db.GetType() == typeof(TramaSqlConnection) && db.CanUpsertOne(map, options)
            ? db : null;

    public static WriteResult BulkInsert<T>(this ITramaSqlConnection session, BulkMap<T> map, IEnumerable<T> items,
        WriteOptions? options = null) =>
        Writes(session).Write(BulkOperation.Insert, map, items, options);

    public static WriteResult BulkUpdate<T>(this ITramaSqlConnection session, BulkMap<T> map, IEnumerable<T> items,
        WriteOptions? options = null) =>
        Writes(session).Write(BulkOperation.Update, map, items, options);

    public static WriteResult BulkDelete<T>(this ITramaSqlConnection session, BulkMap<T> map, IEnumerable<T> items,
        WriteOptions? options = null) =>
        Writes(session).Write(BulkOperation.Delete, map, items, options);

    public static WriteResult BulkUpsert<T>(this ITramaSqlConnection session, BulkMap<T> map, IEnumerable<T> items,
        WriteOptions? options = null) =>
        Writes(session).Write(BulkOperation.Upsert, map, items, options);

    public static Task<WriteResult> ExecuteBatchAsync(this ITramaSqlConnection session, IEnumerable<Sql> commands,
        WriteOptions? options = null, CancellationToken cancellationToken = default) =>
        Writes(session).ExecuteBatchAsync(commands, options, cancellationToken);

    public static Task<WriteResult> ExecuteBatchAsync<T>(this ITramaSqlConnection session, string sql, IEnumerable<T> items,
        WriteOptions? options = null, CancellationToken cancellationToken = default) =>
        Writes(session).ExecuteBatchAsync(Statements(sql, items), options, cancellationToken);

    public static Task<WriteResult> UpsertAsync<T>(this ITramaSqlConnection session, BulkMap<T> map, T item,
        WriteOptions? options = null, CancellationToken cancellationToken = default) =>
        DirectUpsert(session, map, options) is { } db
            ? SingleUpsert.Run(db, map, item, options, true, cancellationToken).AsTask()
            : Writes(session).WriteAsync(BulkOperation.Upsert, map, new[] { item }, options, cancellationToken);

    public static Task<WriteResult> BulkInsertAsync<T>(this ITramaSqlConnection session, BulkMap<T> map, IEnumerable<T> items,
        WriteOptions? options = null, CancellationToken cancellationToken = default) =>
        Writes(session).WriteAsync(BulkOperation.Insert, map, items, options, cancellationToken);

    public static Task<WriteResult> BulkInsertAsync<T>(this ITramaSqlConnection session, BulkMap<T> map, IAsyncEnumerable<T> items,
        WriteOptions? options = null, CancellationToken cancellationToken = default) =>
        Writes(session).WriteAsync(BulkOperation.Insert, map, items, options, cancellationToken);

    public static Task<WriteResult> BulkUpdateAsync<T>(this ITramaSqlConnection session, BulkMap<T> map, IEnumerable<T> items,
        WriteOptions? options = null, CancellationToken cancellationToken = default) =>
        Writes(session).WriteAsync(BulkOperation.Update, map, items, options, cancellationToken);

    public static Task<WriteResult> BulkUpdateAsync<T>(this ITramaSqlConnection session, BulkMap<T> map, IAsyncEnumerable<T> items,
        WriteOptions? options = null, CancellationToken cancellationToken = default) =>
        Writes(session).WriteAsync(BulkOperation.Update, map, items, options, cancellationToken);

    public static Task<WriteResult> BulkDeleteAsync<T>(this ITramaSqlConnection session, BulkMap<T> map, IEnumerable<T> items,
        WriteOptions? options = null, CancellationToken cancellationToken = default) =>
        Writes(session).WriteAsync(BulkOperation.Delete, map, items, options, cancellationToken);

    public static Task<WriteResult> BulkDeleteAsync<T>(this ITramaSqlConnection session, BulkMap<T> map, IAsyncEnumerable<T> items,
        WriteOptions? options = null, CancellationToken cancellationToken = default) =>
        Writes(session).WriteAsync(BulkOperation.Delete, map, items, options, cancellationToken);

    public static Task<WriteResult> BulkUpsertAsync<T>(this ITramaSqlConnection session, BulkMap<T> map, IEnumerable<T> items,
        WriteOptions? options = null, CancellationToken cancellationToken = default) =>
        Writes(session).WriteAsync(BulkOperation.Upsert, map, items, options, cancellationToken);

    public static Task<WriteResult> BulkUpsertAsync<T>(this ITramaSqlConnection session, BulkMap<T> map, IAsyncEnumerable<T> items,
        WriteOptions? options = null, CancellationToken cancellationToken = default) =>
        Writes(session).WriteAsync(BulkOperation.Upsert, map, items, options, cancellationToken);
}
