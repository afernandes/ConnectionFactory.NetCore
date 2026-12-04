using System.Data.Common;
using System.Diagnostics;

namespace TramaSql;

internal static class SingleUpsert
{
    private static readonly WriteOptions Defaults = new();
    private static readonly WriteResult One = new(WriteStrategy.Sequential, 1, 1, 1, Array.Empty<object>());

    internal static async ValueTask<WriteResult> Run<T>(TramaSqlConnection session, BulkMap<T> map, T item,
        WriteOptions? options, bool asyncIO, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        options?.Validate();
        options ??= Defaults;
        var plan = map.Plan(session, BulkOperation.Upsert);
        using var activity = TramaSqlDiagnostics.Source.StartActivity("BulkUpsert", ActivityKind.Client);
        activity?.SetTag("tramasql.strategy", nameof(WriteStrategy.Sequential));
        DbCommand? command = null;
        try
        {
            ArgumentNullException.ThrowIfNull(item);
            if (plan.Columns.Length > options.ParameterLimit)
                throw new ArgumentException("A single command exceeds ParameterLimit.");
            if (asyncIO) await session.OpenAsync(token).ConfigureAwait(false);
            else session.Open();
            bool sqlite = session.Dialect == SqliteDialect.Instance;
            bool postgres = session.Provider.IsPostgres;
            bool useCommandInspector = session.Options.TransactionStateInspector != null;
            var transaction = useCommandInspector ? null : session.GetTransaction(null);
            string sql = postgres && transaction != null ? plan.ProtectedPostgres :
                sqlite || postgres ? plan.Statement : plan.GuardedUpsert(map, transaction != null);
            bool reusable = sqlite || (plan.FixedParameters && (postgres || plan.Driver.FullName == "Microsoft.Data.SqlClient.SqlConnection"));
            var slot = reusable && session.Options.Converters == null && options.CommandTimeout == null &&
                session.Options.TransactionStateInspector == null
                ? PreparedUpsert.For(session.Connection, !sqlite && transaction != null) : null;
            command = slot?.Rent(session.Connection, sql, sqlite) ?? session.Connection.CreateCommand();
            command.Transaction = useCommandInspector ? session.GetTransaction(command) : transaction;
            if (options.CommandTimeout is int timeout) command.CommandTimeout = timeout;
            bool fresh = command.Parameters.Count == 0;
            if (fresh)
            {
                command.CommandText = sql;
                for (int i = 0; i < plan.Columns.Length; i++)
                {
                    var value = plan.Columns[i].Read(item);
                    if (postgres && value?.GetType() == typeof(object))
                        throw new InvalidCastException("Npgsql requires a concrete parameter value.");
                    SqlCommandBinding.AddInput(command, session.Options, session.Dialect, plan.Names[i], value);
                    if (slot != null && !sqlite) command.Parameters[i].DbType = PreparedUpsert.TypeOf(plan.Columns[i].Type)!.Value;
                }
                // Microsoft.Data.Sqlite prepares lazily and rebinds on schema changes.
                if (slot != null && !sqlite && !postgres) command.Prepare();
            }
            else
            {
                for (int i = 0; i < plan.Columns.Length; i++)
                    command.Parameters[i].Value = plan.Columns[i].Read(item) ?? DBNull.Value;
            }

            // MERGE supports implicit commit. SQLite needs a transaction to undo
            // changes made before a trigger raises FAIL. A borrowed transaction stays pending.
            token.ThrowIfCancellationRequested();
            int count = postgres ? await PostgresUpsert.Execute(command, slot?.PrepareOnReuse == true, asyncIO, token).ConfigureAwait(false) :
                sqlite && command.Transaction == null ? slot!.ExecuteSqlite(command, token) :
                asyncIO ? await command.ExecuteNonQueryAsync(token).ConfigureAwait(false) : command.ExecuteNonQuery();
            if (slot != null)
            {
                if (postgres) slot.PrepareOnReuse = fresh;
                slot.Return(command);
                command = null;
            }
            activity?.SetTag("tramasql.submitted", 1L);
            return count == 1 ? One : new(WriteStrategy.Sequential, 1, count < 0 ? null : count, 1, Array.Empty<object>());
        }
        catch (Exception error)
        {
            var failure = error is DbException && error.Message == BulkSql<T>.MissingKey
                ? new InvalidOperationException(BulkSql<T>.MissingKey, error) : error;
            activity?.SetStatus(ActivityStatusCode.Error, failure.GetType().Name);
            failure.Data["TramaSql.Operation"] = "BulkUpsert";
            failure.Data["TramaSql.InputsConsumed"] = 0L;
            if (failure != error) throw failure;
            throw;
        }
        finally { command?.Dispose(); }
    }
}
