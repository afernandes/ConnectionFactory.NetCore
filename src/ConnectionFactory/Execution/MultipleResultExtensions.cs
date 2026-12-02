namespace ConnectionFactory;

public static class MultipleResultExtensions
{
    public static IQueryResults QueryMultiple(this ICfConnection session, Sql sql, QueryOptions? options = null) =>
        GetCapability(session).QueryMultiple(sql, options);

    public static Task<IQueryResults> QueryMultipleAsync(this ICfConnection session, Sql sql,
        QueryOptions? options = null, CancellationToken cancellationToken = default) =>
        GetCapability(session).QueryMultipleAsync(sql, options, cancellationToken);

    private static IMultipleResultSession GetCapability(ICfConnection session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session as IMultipleResultSession ?? throw new NotSupportedException(
            $"Session '{session.GetType().Name}' must implement {nameof(IMultipleResultSession)} to read multiple result sets.");
    }
}
