namespace ConnectionFactory;

/// <summary>Optional session capability for executing one statement with several result sets.</summary>
public interface IMultipleResultSession
{
    IQueryResults QueryMultiple(Sql sql, QueryOptions? options = null);
    Task<IQueryResults> QueryMultipleAsync(Sql sql, QueryOptions? options = null,
        CancellationToken cancellationToken = default);
}
