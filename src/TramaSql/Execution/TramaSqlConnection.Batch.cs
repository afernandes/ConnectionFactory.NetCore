namespace TramaSql;

public partial class TramaSqlConnection
{
    /// <summary>Executes one text command per item and returns the affected row count, or -1 if unknown.</summary>
    public int ExecuteMany<T>(string sql, IEnumerable<T> items, QueryOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        ArgumentNullException.ThrowIfNull(items);
        using var iterator = items.GetEnumerator();
        if (!iterator.MoveNext()) return 0;

        return Run(Sql.Text(sql, iterator.Current), options, "ExecuteMany", lease =>
        {
            int total = 0;
            var reuse = CreateReusableSink<T>();
            do
            {
                total = AddAffected(total, lease.Command.ExecuteNonQuery());
                lease.CompleteItem();
                if (!iterator.MoveNext()) return total;
                BindItem(lease, iterator.Current, reuse);
                Options.ConfigureCommand?.Invoke(lease.Command);
            } while (true);
        }, completeOutputsPerItem: true);
    }

    public async Task<int> ExecuteManyAsync<T>(string sql, IEnumerable<T> items, QueryOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        ArgumentNullException.ThrowIfNull(items);
        cancellationToken.ThrowIfCancellationRequested();
        using var iterator = items.GetEnumerator();
        if (!iterator.MoveNext()) return 0;

        return await RunAsync(Sql.Text(sql, iterator.Current), options, "ExecuteMany", async (lease, token) =>
        {
            int total = 0;
            var reuse = CreateReusableSink<T>();
            do
            {
                token.ThrowIfCancellationRequested();
                total = AddAffected(total, await lease.Command.ExecuteNonQueryAsync(token).ConfigureAwait(false));
                lease.CompleteItem();
                token.ThrowIfCancellationRequested();
                if (!iterator.MoveNext()) return total;
                BindItem(lease, iterator.Current, reuse);
                Options.ConfigureCommand?.Invoke(lease.Command);
            } while (true);
        }, cancellationToken, completeOutputsPerItem: true).ConfigureAwait(false);
    }

    private WriteParameterSink? CreateReusableSink<T>() =>
        Dialect == SqliteDialect.Instance && Options.ParameterFactory == null && Options.ConfigureCommand == null &&
        typeof(T).IsSealed && !typeof(System.Collections.IEnumerable).IsAssignableFrom(typeof(T)) &&
        !typeof(TramaSqlParameter).IsAssignableFrom(typeof(T))
            ? new WriteParameterSink(Options) : null;

    private void BindItem<T>(CommandLease lease, T item, WriteParameterSink? reuse)
    {
        if (reuse == null) lease.BindNext(item, Dialect);
        else
        {
            reuse.Start(lease.Command, null, true);
            ParameterBinder.Bind(item, reuse, Dialect);
            reuse.Trim();
        }
    }

    private static int AddAffected(int total, int count) =>
        total < 0 || count < 0 ? -1 : checked(total + count);
}
