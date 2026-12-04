using System.Data.Common;
using System.Diagnostics;

namespace TramaSql;

internal static class WritePipeline<T>
{
    internal static async Task<WriteResult> Run(TramaSqlConnection session, BulkOperation? operation,
        BulkMap<T>? map, IEnumerable<T>? items, IAsyncEnumerable<T>? stream, WriteOptions? options, bool asyncIO, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (stream == null) ArgumentNullException.ThrowIfNull(items);
        if (operation != null) ArgumentNullException.ThrowIfNull(map);
        options ??= new();
        options.Validate();
        var plan = map?.Plan(session, operation!.Value);
        if (plan == null && options.ValidateSchema)
            throw new ArgumentException("Schema validation requires a bulk map.");
        var strategy = Select(session, map, operation, options);
        int blockSize = options.BatchSize ?? strategy switch
        {
            WriteStrategy.Staged => 4096,
            WriteStrategy.BulkCopy when session.Provider.IsSqlServer ||
                session.Connection.GetType().FullName == "Npgsql.NpgsqlConnection" => 16384,
            _ => 512
        };
        var name = operation == null ? "ExecuteBatch" : "Bulk" + operation;
        using var activity = TramaSqlDiagnostics.Source.StartActivity(name, ActivityKind.Client);
        activity?.SetTag("tramasql.strategy", strategy.ToString());
        DbTransaction? owned = null;
        long index = 0;
        try
        {
            WriteResult result;
            var iterator = items?.GetEnumerator();
            var reader = stream?.GetAsyncEnumerator(token);
            try
            {
                if (!(reader == null ? iterator!.MoveNext() : await reader.MoveNextAsync().ConfigureAwait(false)))
                    return new(strategy, 0, 0, 0, Array.Empty<object>());

                if (asyncIO) await session.OpenAsync(token).ConfigureAwait(false);
                else session.Open();
                var transaction = session.Transaction;
                if (transaction == null)
                    transaction = owned = asyncIO
                        ? await session.Connection.BeginTransactionAsync(token).ConfigureAwait(false)
                        : session.Connection.BeginTransaction();
                if (plan?.KeyProbe is string keyProbe)
                {
                    using var check = session.Connection.CreateCommand();
                    check.Transaction = transaction;
                    check.CommandText = keyProbe;
                    if (options.CommandTimeout is int timeout) check.CommandTimeout = timeout;
                    if ((asyncIO ? await check.ExecuteScalarAsync(token).ConfigureAwait(false) : check.ExecuteScalar()) == null)
                        throw new InvalidOperationException("Mapped keys must match a primary key or an unfiltered unique index. MySQL upsert requires exactly one unique index.");
                }
                if (options.ValidateSchema)
                {
                    using var probe = session.Connection.CreateCommand();
                    probe.Transaction = transaction;
                    probe.CommandText = plan!.SchemaProbe;
                    if (options.CommandTimeout is int timeout) probe.CommandTimeout = timeout;
                    using var schema = asyncIO ? await probe.ExecuteReaderAsync(token).ConfigureAwait(false) : probe.ExecuteReader();
                }
                StagedWrite<T>? staging = null;
                if (strategy == WriteStrategy.Staged)
                {
                    staging = new(session, map!, plan!, operation!.Value);
                    await staging.Create(transaction, options.CommandTimeout, asyncIO, token).ConfigureAwait(false);
                }
                using var writer = new WriteExecutor<T>(session, transaction, options,
                    staging == null ? strategy : WriteStrategy.BulkCopy,
                    staging == null ? map : map!.Table(staging.Table), plan, blockSize, asyncIO, token);
                do
                {
                    token.ThrowIfCancellationRequested();
                    var row = reader == null ? iterator!.Current : reader.Current;
                    ArgumentNullException.ThrowIfNull(row);
                    await writer.Append(row).ConfigureAwait(false);
                    index++;
                } while (reader == null ? iterator!.MoveNext() : await reader.MoveNextAsync().ConfigureAwait(false));
                await writer.Flush().ConfigureAwait(false);
                result = writer.Result(index);
                if (staging != null)
                {
                    int count = await staging.Apply(transaction, options.CommandTimeout, asyncIO, token).ConfigureAwait(false);
                    result = result with { Strategy = strategy, Affected = count < 0 ? null : count };
                }
            }
            finally
            {
                iterator?.Dispose();
                if (reader != null) await reader.DisposeAsync().ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();
            if (owned != null)
            {
                if (asyncIO) await owned.CommitAsync(token).ConfigureAwait(false);
                else owned.Commit();
            }
            activity?.SetTag("tramasql.submitted", index);
            return result;
        }
        catch (Exception error)
        {
            activity?.SetStatus(ActivityStatusCode.Error, error.GetType().Name);
            error.Data["TramaSql.Operation"] = name;
            error.Data["TramaSql.InputsConsumed"] = index;
            if (owned != null)
            {
                try
                {
                    if (asyncIO) await owned.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                    else owned.Rollback();
                }
                catch (Exception rollback) { error.Data["TramaSql.RollbackError"] = rollback; }
            }
            throw;
        }
        finally
        {
            if (owned != null)
            {
                if (asyncIO) await owned.DisposeAsync().ConfigureAwait(false);
                else owned.Dispose();
            }
        }
    }

    private static WriteStrategy Select(TramaSqlConnection session, BulkMap<T>? map, BulkOperation? operation, WriteOptions options)
    {
        bool grouped = map?.ReturnedColumn == null && !options.RequireOneRow &&
            session.Options.ConfigureCommand == null && session.Options.ParameterFactory == null;
        bool batch = grouped && session.Connection.CanCreateBatch;
        bool native = grouped && session.Dialect is not IMappedWriteDialect && session.Options.Converters == null &&
            session.Options.BulkInsertProvider?.Supports(session.Connection) == true;
        bool copy = native && operation == BulkOperation.Insert;
        return options.Strategy switch
        {
            WriteStrategy.Auto => copy ? WriteStrategy.BulkCopy : batch ? WriteStrategy.DbBatch : WriteStrategy.Sequential,
            WriteStrategy.DbBatch when batch => WriteStrategy.DbBatch,
            WriteStrategy.BulkCopy when copy => WriteStrategy.BulkCopy,
            WriteStrategy.Staged when native && operation is BulkOperation.Update or BulkOperation.Upsert or BulkOperation.Delete &&
                (session.Provider.IsSqlServer || session.Connection.GetType().FullName == "Npgsql.NpgsqlConnection") => WriteStrategy.Staged,
            WriteStrategy.Sequential => WriteStrategy.Sequential,
            _ => throw new NotSupportedException($"Cannot use {options.Strategy} with this session, operation or options.")
        };
    }
}
