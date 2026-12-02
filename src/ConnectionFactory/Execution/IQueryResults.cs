namespace ConnectionFactory;

/// <summary>Sequential result sets owned by the caller. Each read advances to the next result set.</summary>
public interface IQueryResults : IDisposable, IAsyncDisposable
{
    List<T> Read<T>();
    T ReadSingle<T>();
    Task<List<T>> ReadAsync<T>(CancellationToken cancellationToken = default);
    Task<T> ReadSingleAsync<T>(CancellationToken cancellationToken = default);
    IAsyncEnumerable<T> StreamAsync<T>(CancellationToken cancellationToken = default);
}
