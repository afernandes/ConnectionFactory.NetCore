using System.Data.Common;
using System.Runtime.CompilerServices;

namespace ConnectionFactory;

public partial class CfConnection : IMultipleResultSession
{
    public List<T> Query<T>(Sql sql, QueryOptions? options = null) =>
        Run(sql, options, "Query", static lease =>
        {
            using var reader = lease.Command.ExecuteReader();
            return RowReader.List<T>(reader, lease.Strict, converters: lease.Converters);
        });

    public T QueryFirst<T>(Sql sql, QueryOptions? options = null) =>
        Run(sql, options, "QueryFirst", static lease =>
        {
            using var reader = lease.Command.ExecuteReader();
            return RowReader.One<T>(reader, lease.Strict, required: true, single: false, converters: lease.Converters)!;
        });

    public T? QueryFirstOrDefault<T>(Sql sql, QueryOptions? options = null) =>
        Run(sql, options, "QueryFirstOrDefault", static lease =>
        {
            using var reader = lease.Command.ExecuteReader();
            return RowReader.One<T>(reader, lease.Strict, required: false, single: false, converters: lease.Converters);
        });

    public T QuerySingle<T>(Sql sql, QueryOptions? options = null) =>
        Run(sql, options, "QuerySingle", static lease =>
        {
            using var reader = lease.Command.ExecuteReader();
            return RowReader.One<T>(reader, lease.Strict, required: true, single: true, converters: lease.Converters)!;
        });

    public T? QuerySingleOrDefault<T>(Sql sql, QueryOptions? options = null) =>
        Run(sql, options, "QuerySingleOrDefault", static lease =>
        {
            using var reader = lease.Command.ExecuteReader();
            return RowReader.One<T>(reader, lease.Strict, required: false, single: true, converters: lease.Converters);
        });

    public int Execute(Sql sql, QueryOptions? options = null) =>
        Run(sql, options, "Execute", static lease => lease.Command.ExecuteNonQuery());

    public Task<List<T>> QueryAsync<T>(Sql sql, QueryOptions? options = null, CancellationToken cancellationToken = default) =>
        RunAsync(sql, options, "Query", static async (lease, token) =>
        {
            await using var reader = await lease.Command.ExecuteReaderAsync(token).ConfigureAwait(false);
            return await RowReader.ListAsync<T>(reader, lease.Strict, token, converters: lease.Converters).ConfigureAwait(false);
        }, cancellationToken);

    public Task<T> QueryFirstAsync<T>(Sql sql, QueryOptions? options = null, CancellationToken cancellationToken = default) =>
        RunAsync(sql, options, "QueryFirst", static async (lease, token) =>
        {
            await using var reader = await lease.Command.ExecuteReaderAsync(token).ConfigureAwait(false);
            return (await RowReader.OneAsync<T>(reader, lease.Strict, required: true, single: false, token, lease.Converters).ConfigureAwait(false))!;
        }, cancellationToken);

    public Task<T?> QueryFirstOrDefaultAsync<T>(Sql sql, QueryOptions? options = null, CancellationToken cancellationToken = default) =>
        RunAsync(sql, options, "QueryFirstOrDefault", static async (lease, token) =>
        {
            await using var reader = await lease.Command.ExecuteReaderAsync(token).ConfigureAwait(false);
            return await RowReader.OneAsync<T>(reader, lease.Strict, required: false, single: false, token, converters: lease.Converters).ConfigureAwait(false);
        }, cancellationToken);

    public Task<T> QuerySingleAsync<T>(Sql sql, QueryOptions? options = null, CancellationToken cancellationToken = default) =>
        RunAsync(sql, options, "QuerySingle", static async (lease, token) =>
        {
            await using var reader = await lease.Command.ExecuteReaderAsync(token).ConfigureAwait(false);
            return (await RowReader.OneAsync<T>(reader, lease.Strict, required: true, single: true, token, lease.Converters).ConfigureAwait(false))!;
        }, cancellationToken);

    public Task<T?> QuerySingleOrDefaultAsync<T>(Sql sql, QueryOptions? options = null, CancellationToken cancellationToken = default) =>
        RunAsync(sql, options, "QuerySingleOrDefault", static async (lease, token) =>
        {
            await using var reader = await lease.Command.ExecuteReaderAsync(token).ConfigureAwait(false);
            return await RowReader.OneAsync<T>(reader, lease.Strict, required: false, single: true, token, converters: lease.Converters).ConfigureAwait(false);
        }, cancellationToken);

    public Task<int> ExecuteAsync(Sql sql, QueryOptions? options = null, CancellationToken cancellationToken = default) =>
        RunAsync(sql, options, "Execute", static (lease, token) => lease.Command.ExecuteNonQueryAsync(token), cancellationToken);

    internal TResult Run<TResult>(Sql sql, QueryOptions? options, string operation, Func<CommandLease, TResult> action,
        bool completeOutputsPerItem = false)
    {
        Open();
        using var lease = new CommandLease(this, sql, options, operation, options?.Logger, completeOutputsPerItem);
        try { return action(lease); }
        catch (Exception error)
        {
            lease.Fail(error);
            throw;
        }
    }

    internal async Task<TResult> RunAsync<TResult>(Sql sql, QueryOptions? options, string operation,
        Func<CommandLease, CancellationToken, Task<TResult>> action, CancellationToken cancellationToken,
        bool completeOutputsPerItem = false)
    {
        await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var lease = new CommandLease(this, sql, options, operation, options?.Logger, completeOutputsPerItem);
        try { return await action(lease, cancellationToken).ConfigureAwait(false); }
        catch (Exception error)
        {
            lease.Fail(error);
            cancellationToken.ThrowIfCancellationRequested();
            throw;
        }
    }

    public async IAsyncEnumerable<T> StreamAsync<T>(Sql sql, QueryOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await using var results = await OpenResultsAsync(sql, options, "StreamAsync", cancellationToken).ConfigureAwait(false);
        var map = results.GetMapper<T>();
        while (await results.MoveAsync(cancellationToken).ConfigureAwait(false))
            yield return results.Materialize(map);
    }

    IQueryResults IMultipleResultSession.QueryMultiple(Sql sql, QueryOptions? options) =>
        QueryMultiple(sql, options);

    async Task<IQueryResults> IMultipleResultSession.QueryMultipleAsync(Sql sql, QueryOptions? options,
        CancellationToken cancellationToken) =>
        await QueryMultipleAsync(sql, options, cancellationToken).ConfigureAwait(false);

    public QueryResults QueryMultiple(Sql sql, QueryOptions? options = null)
    {
        Open();
        var lease = new CommandLease(this, sql, options, "QueryMultiple", options?.Logger);
        try { return new QueryResults(lease, lease.Command.ExecuteReader()); }
        catch (Exception error)
        {
            lease.Fail(error);
            lease.Dispose();
            throw;
        }
    }

    public Task<QueryResults> QueryMultipleAsync(Sql sql, QueryOptions? options = null,
        CancellationToken cancellationToken = default) =>
        OpenResultsAsync(sql, options, "QueryMultiple", cancellationToken);

    private async Task<QueryResults> OpenResultsAsync(Sql sql, QueryOptions? options, string operation,
        CancellationToken cancellationToken)
    {
        await OpenAsync(cancellationToken).ConfigureAwait(false);
        var lease = new CommandLease(this, sql, options, operation, options?.Logger);
        try { return new QueryResults(lease, await lease.Command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false)); }
        catch (Exception error)
        {
            lease.Fail(error);
            await lease.DisposeAsync().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            throw;
        }
    }
}
