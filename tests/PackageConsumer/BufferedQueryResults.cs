using System.Runtime.CompilerServices;
using ConnectionFactory;

// A database-free result fixture for repository tests in the consuming application.
internal sealed class BufferedQueryResults(IEnumerable<object[]> results) : IQueryResults
{
    private readonly Queue<object[]> _sets = new(results);
    private bool _disposed;
    private bool _streaming;

    public List<T> Read<T>() => Take().Cast<T>().ToList();
    public T ReadSingle<T>() => (T)Take().Single();

    public Task<List<T>> ReadAsync<T>(CancellationToken cancellationToken = default)
    {
        CheckCancellation(cancellationToken);
        return Task.FromResult(Read<T>());
    }

    public Task<T> ReadSingleAsync<T>(CancellationToken cancellationToken = default)
    {
        CheckCancellation(cancellationToken);
        return Task.FromResult(ReadSingle<T>());
    }

    public async IAsyncEnumerable<T> StreamAsync<T>([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        CheckCancellation(cancellationToken);
        var rows = BeginRead();
        _streaming = true;
        try
        {
            await Task.CompletedTask;
            foreach (var row in rows)
            {
                CheckCancellation(cancellationToken);
                ObjectDisposedException.ThrowIf(_disposed, this);
                yield return (T)row;
            }
        }
        finally
        {
            _streaming = false;
            if (_sets.Count == 0) Dispose();
        }
    }

    private object[] Take()
    {
        var rows = BeginRead();
        if (_sets.Count == 0) Dispose();
        return rows;
    }

    private object[] BeginRead()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_streaming) throw new InvalidOperationException("Complete the current result before reading the next.");
        return _sets.Dequeue();
    }

    private void CheckCancellation(CancellationToken token)
    {
        if (!token.IsCancellationRequested) return;
        Dispose();
        token.ThrowIfCancellationRequested();
    }

    public void Dispose()
    {
        _disposed = true;
        _sets.Clear();
    }

    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }
}
