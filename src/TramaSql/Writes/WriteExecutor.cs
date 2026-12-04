using System.Data;
using System.Data.Common;

namespace TramaSql;

internal sealed class WriteExecutor<T>(TramaSqlConnection session, DbTransaction transaction, WriteOptions options,
    WriteStrategy strategy, BulkMap<T>? map, BulkSql<T>? plan, int blockSize, bool asyncIO, CancellationToken token) : IDisposable
{
    private readonly WriteParameterSink _sink = new(session.Options);
    private readonly List<object> _keys = [];
    private DbBatch? _batch;
    private DbCommand? _command;
    private BulkBlock? _block;
    private long? _affected = 0;
    private long _batches;
    private int _parameters;
    private long _payload;

    internal WriteResult Result(long submitted) => new(strategy, submitted, _affected, _batches, _keys.AsReadOnly());

    internal async ValueTask Append(T row)
    {
        if (strategy == WriteStrategy.BulkCopy)
        {
            _block ??= new(map!.TableName!, map.Schema, plan!.Columns.Select(c => c.Name).ToArray(),
                plan.Columns.Select(c => c.Type).ToArray());
            var values = _block.AllocateRow();
            for (int i = 0; i < values.Length; i++)
                values[i] = Snapshot(plan!.Columns[i].Read(row));
            if (_block.Count == blockSize || _payload >= options.PayloadLimit)
                await Flush().ConfigureAwait(false);
            return;
        }

        DbBatchCommand? next = null;
        if (strategy == WriteStrategy.DbBatch)
        {
            if (_batch == null)
            {
                _batch = session.Connection.CreateBatch();
                _batch.Transaction = transaction;
                if (options.CommandTimeout is int timeout) _batch.Timeout = timeout;
            }
            next = _batch.CreateBatchCommand();
        }
        else if (_command == null)
        {
            _command = session.Connection.CreateCommand();
            session.Provider.ConfigureCommand(_command);
            _command.Transaction = transaction;
            if (options.CommandTimeout is int timeout) _command.CommandTimeout = timeout;
        }

        bool reuse = _command != null && session.Dialect == SqliteDialect.Instance &&
            session.Options.ConfigureCommand == null && session.Options.ParameterFactory == null;
        _sink.Start(_command, next, reuse);
        string text;
        if (plan == null)
        {
            var sql = (Sql)(object)row!;
            if (sql.CommandType != CommandType.Text)
                throw new NotSupportedException("ExecuteBatch accepts text commands only.");
            text = sql.Bind(_sink, session.Dialect);
        }
        else
        {
            text = plan.Statement;
            if (reuse && session.Options.Converters == null && _command!.Parameters.Count == plan.Columns.Length)
            {
                // A fixed SQLite map binds only inputs, in projection order. Preserve Read's
                // key/null checks, but avoid resolving every parameter name on every row.
                var parameters = _command.Parameters;
                for (int i = 0; i < plan.Columns.Length; i++)
                    parameters[i].Value = plan.Columns[i].Read(row) ?? DBNull.Value;
            }
            else
            {
                for (int i = 0; i < plan.Columns.Length; i++)
                    _sink.BindInput(plan.Names[i], plan.Columns[i].Read(row), session.Dialect);
            }
        }
        if (next != null)
        {
            next.CommandText = text;
            var count = next.Parameters.Count;
            if (count > options.ParameterLimit)
                throw new ArgumentException("A single command exceeds ParameterLimit.");
            if (count > options.ParameterLimit - _parameters) await Flush().ConfigureAwait(false);
            _parameters += count;
            _payload += 2L * text.Length;
            foreach (DbParameter parameter in next.Parameters)
            {
                var value = Snapshot(parameter.Value);
                if (value is byte[]) parameter.Value = value;
            }
            _batch!.BatchCommands.Add(next);
            if (_batch.BatchCommands.Count == blockSize || _payload >= options.PayloadLimit)
                await Flush().ConfigureAwait(false);
            return;
        }

        if (plan == null) _sink.Trim();
        if (_command!.CommandText != text) _command.CommandText = text;
        session.Options.ConfigureCommand?.Invoke(_command);
        if (map?.ReturnedColumn != null)
        {
            using var reader = asyncIO ? await _command.ExecuteReaderAsync(token).ConfigureAwait(false) : _command.ExecuteReader();
            if (!(asyncIO ? await reader.ReadAsync(token).ConfigureAwait(false) : reader.Read()) || reader.IsDBNull(0))
                throw new DataException("Expected a non-null returned key.");
            _keys.Add(reader.GetValue(0));
            if ((asyncIO ? await reader.ReadAsync(token).ConfigureAwait(false) : reader.Read()) ||
                (asyncIO ? await reader.NextResultAsync(token).ConfigureAwait(false) : reader.NextResult()))
                throw new DataException("Expected exactly one returned key.");
            Count(1);
        }
        else
        {
            var count = asyncIO ? await _command.ExecuteNonQueryAsync(token).ConfigureAwait(false) : _command.ExecuteNonQuery();
            if (options.RequireOneRow && count != 1)
                throw new DBConcurrencyException($"Expected one affected row, driver reported {count}.");
            Count(count);
        }
    }

    private object? Snapshot(object? value)
    {
        _payload += value switch { string s => 2L * s.Length, byte[] b => b.Length, _ => 16 };
        return value is byte[] bytes ? bytes.Clone() : value;
    }

    internal async ValueTask Flush()
    {
        token.ThrowIfCancellationRequested();
        if (_block is { Count: > 0 })
        {
            var provider = session.Options.BulkInsertProvider!;
            Count(asyncIO
                ? await provider.WriteAsync(session.Connection, transaction, _block, options.CommandTimeout, token).ConfigureAwait(false)
                : provider.Write(session.Connection, transaction, _block, options.CommandTimeout));
            _block.Clear();
        }
        else if (_batch?.BatchCommands.Count > 0)
        {
            Count(asyncIO ? await _batch.ExecuteNonQueryAsync(token).ConfigureAwait(false) : _batch.ExecuteNonQuery());
            _batch.BatchCommands.Clear();
        }
        _payload = 0;
        _parameters = 0;
    }

    private void Count(long? count)
    {
        _affected = count < 0 ? null : checked(_affected + count);
        _batches++;
    }

    public void Dispose()
    {
        _batch?.Dispose();
        _command?.Dispose();
    }
}
