using System.Data;
using System.Data.Common;

namespace ConnectionFactory;

/// <summary>A unit of work for sequential queries and commands on one connection.</summary>
public interface ICfConnection : IDisposable, IAsyncDisposable
{
    List<T> Query<T>(Sql sql, QueryOptions? options = null);
    Task<List<T>> QueryAsync<T>(Sql sql, QueryOptions? options = null, CancellationToken cancellationToken = default);

    T QueryFirst<T>(Sql sql, QueryOptions? options = null);
    Task<T> QueryFirstAsync<T>(Sql sql, QueryOptions? options = null, CancellationToken cancellationToken = default);

    T? QueryFirstOrDefault<T>(Sql sql, QueryOptions? options = null);
    Task<T?> QueryFirstOrDefaultAsync<T>(Sql sql, QueryOptions? options = null, CancellationToken cancellationToken = default);

    T QuerySingle<T>(Sql sql, QueryOptions? options = null);
    Task<T> QuerySingleAsync<T>(Sql sql, QueryOptions? options = null, CancellationToken cancellationToken = default);

    T? QuerySingleOrDefault<T>(Sql sql, QueryOptions? options = null);
    Task<T?> QuerySingleOrDefaultAsync<T>(Sql sql, QueryOptions? options = null, CancellationToken cancellationToken = default);

    IAsyncEnumerable<T> StreamAsync<T>(Sql sql, QueryOptions? options = null, CancellationToken cancellationToken = default);

    int Execute(Sql sql, QueryOptions? options = null);
    Task<int> ExecuteAsync(Sql sql, QueryOptions? options = null, CancellationToken cancellationToken = default);

    int ExecuteMany<T>(string sql, IEnumerable<T> items, QueryOptions? options = null);
    Task<int> ExecuteManyAsync<T>(string sql, IEnumerable<T> items, QueryOptions? options = null,
        CancellationToken cancellationToken = default);

    DbTransaction BeginTransaction(IsolationLevel isolationLevel = IsolationLevel.Unspecified);
    Task<DbTransaction> BeginTransactionAsync(IsolationLevel isolationLevel = IsolationLevel.Unspecified,
        CancellationToken cancellationToken = default);
}
