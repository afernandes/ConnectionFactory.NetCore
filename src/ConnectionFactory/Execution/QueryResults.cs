using System.Data;
using System.Data.Common;
using System.Runtime.CompilerServices;

namespace ConnectionFactory;

/// <summary>Sequential result sets. Dispose to release unread results and complete output parameters.</summary>
public sealed class QueryResults : IQueryResults
{
    private readonly CommandLease _lease;
    private readonly DbDataReader _reader;
    private bool _disposed;
    private int _reading;

    internal QueryResults(CommandLease lease, DbDataReader reader)
    {
        _lease = lease;
        _reader = reader;
    }

    private void BeginRead()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Interlocked.Exchange(ref _reading, 1) != 0)
            throw new InvalidOperationException("Read each result set sequentially.");
    }

    public List<T> Read<T>() => ReadGrid(static (reader, lease) => RowReader.List<T>(reader, lease.Strict, lease.Converters));

    public T ReadSingle<T>() => ReadGrid(static (reader, lease) =>
        RowReader.One<T>(reader, lease.Strict, required: true, single: true, lease.Converters)!);

    private TResult ReadGrid<TResult>(Func<DbDataReader, CommandLease, TResult> read)
    {
        BeginRead();
        try
        {
            var result = read(_reader, _lease);
            if (!_reader.NextResult()) Dispose();
            return result;
        }
        catch (Exception error)
        {
            _lease.Fail(error);
            Dispose();
            throw;
        }
        finally { Volatile.Write(ref _reading, 0); }
    }

    public Task<List<T>> ReadAsync<T>(CancellationToken cancellationToken = default) =>
        ReadGridAsync(static (reader, lease, token) => RowReader.ListAsync<T>(reader, lease.Strict, token, lease.Converters), cancellationToken);

    public Task<T> ReadSingleAsync<T>(CancellationToken cancellationToken = default) =>
        ReadGridAsync(static (reader, lease, token) =>
            RowReader.OneAsync<T>(reader, lease.Strict, required: true, single: true, token, lease.Converters), cancellationToken)!;

    private async Task<TResult> ReadGridAsync<TResult>(Func<DbDataReader, CommandLease, CancellationToken, Task<TResult>> read,
        CancellationToken cancellationToken)
    {
        BeginRead();
        try
        {
            var result = await read(_reader, _lease, cancellationToken).ConfigureAwait(false);
            if (!await _reader.NextResultAsync(cancellationToken).ConfigureAwait(false))
                await DisposeAsync().ConfigureAwait(false);
            return result;
        }
        catch (Exception error)
        {
            _lease.Fail(error);
            await DisposeAsync().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            throw;
        }
        finally { Volatile.Write(ref _reading, 0); }
    }

    /// <summary>Streams the current grid. Disposing its enumerator skips unread rows and advances to the next grid.</summary>
    public async IAsyncEnumerable<T> StreamAsync<T>([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        BeginRead();
        bool advance = false;
        try
        {
            var map = GetMapper<T>();
            while (await MoveAsync(cancellationToken).ConfigureAwait(false))
            {
                var item = Materialize(map);
                advance = true;
                yield return item;
                advance = false;
            }
            advance = true;
        }
        finally
        {
            try
            {
                if (!_disposed && (!advance || cancellationToken.IsCancellationRequested ||
                    !await _reader.NextResultAsync(cancellationToken).ConfigureAwait(false)))
                {
                    await DisposeAsync().ConfigureAwait(false);
                }
            }
            catch (Exception error)
            {
                _lease.Fail(error);
                await DisposeAsync().ConfigureAwait(false);
                throw;
            }
            finally { Volatile.Write(ref _reading, 0); }
        }
    }

    internal Func<IDataRecord, T> GetMapper<T>()
    {
        try { return RowMapper<T>.Get(_reader, _lease.Strict, _lease.Converters); }
        catch (Exception error) { _lease.Fail(error); throw; }
    }

    internal async Task<bool> MoveAsync(CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            return await _reader.ReadAsync(token).ConfigureAwait(false);
        }
        catch (Exception error) { _lease.Fail(error); token.ThrowIfCancellationRequested(); throw; }
    }

    internal T Materialize<T>(Func<IDataRecord, T> map)
    {
        try { return map(_reader); }
        catch (Exception error) { _lease.Fail(error); throw; }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _reader.Dispose(); }
        catch (Exception) when (_lease.HasFailed) { /* Preserve the read failure. */ }
        finally { _lease.Dispose(); }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        try { await _reader.DisposeAsync().ConfigureAwait(false); }
        catch (Exception) when (_lease.HasFailed) { /* Preserve the read failure. */ }
        finally { await _lease.DisposeAsync().ConfigureAwait(false); }
    }
}
