namespace ConnectionFactory;

public partial class CfConnection
{
    public IEnumerable<T> Query<T>(string sql) =>
        Query<T>(Sql.Text(sql));

    public IEnumerable<T> Query<T>(string sql, object? param) =>
        Query<T>(Sql.Text(sql, param));

    public IEnumerable<T> QueryInterpolated<T>(FormattableString sql) =>
        Query<T>(Sql.Interpolated(sql));

    public async Task<IEnumerable<T>> QueryAsync<T>(string sql) =>
        await QueryAsync<T>(Sql.Text(sql)).ConfigureAwait(false);

    public async Task<IEnumerable<T>> QueryAsync<T>(string sql, object? param) =>
        await QueryAsync<T>(Sql.Text(sql, param)).ConfigureAwait(false);

    public async Task<IEnumerable<T>> QueryInterpolatedAsync<T>(FormattableString sql) =>
        await QueryAsync<T>(Sql.Interpolated(sql)).ConfigureAwait(false);

    public async Task<IEnumerable<T>> QueryAsync<T>(string sql, CancellationToken cancellationToken) =>
        await QueryAsync<T>(Sql.Text(sql), cancellationToken: cancellationToken).ConfigureAwait(false);

    public async Task<IEnumerable<T>> QueryAsync<T>(string sql, object? param, CancellationToken cancellationToken) =>
        await QueryAsync<T>(Sql.Text(sql, param), cancellationToken: cancellationToken).ConfigureAwait(false);

    public async Task<IEnumerable<T>> QueryInterpolatedAsync<T>(FormattableString sql, CancellationToken cancellationToken) =>
        await QueryAsync<T>(Sql.Interpolated(sql), cancellationToken: cancellationToken).ConfigureAwait(false);

    public int Execute(string sql) =>
        Execute(Sql.Text(sql));

    public int Execute(string sql, object? param) =>
        Execute(Sql.Text(sql, param));

    public int ExecuteInterpolated(FormattableString sql) =>
        Execute(Sql.Interpolated(sql));

    public Task<int> ExecuteAsync(string sql) =>
        ExecuteAsync(Sql.Text(sql));

    public Task<int> ExecuteAsync(string sql, object? param) =>
        ExecuteAsync(Sql.Text(sql, param));

    public Task<int> ExecuteInterpolatedAsync(FormattableString sql) =>
        ExecuteAsync(Sql.Interpolated(sql));

    public Task<int> ExecuteAsync(string sql, CancellationToken cancellationToken) =>
        ExecuteAsync(Sql.Text(sql), cancellationToken: cancellationToken);

    public Task<int> ExecuteAsync(string sql, object? param, CancellationToken cancellationToken) =>
        ExecuteAsync(Sql.Text(sql, param), cancellationToken: cancellationToken);

    public Task<int> ExecuteInterpolatedAsync(FormattableString sql, CancellationToken cancellationToken) =>
        ExecuteAsync(Sql.Interpolated(sql), cancellationToken: cancellationToken);

    public T QueryFirst<T>(string sql) =>
        QueryFirst<T>(Sql.Text(sql));

    public T QueryFirst<T>(string sql, object? param) =>
        QueryFirst<T>(Sql.Text(sql, param));

    public T QueryFirstInterpolated<T>(FormattableString sql) =>
        QueryFirst<T>(Sql.Interpolated(sql));

    public Task<T> QueryFirstAsync<T>(string sql) =>
        QueryFirstAsync<T>(Sql.Text(sql));

    public Task<T> QueryFirstAsync<T>(string sql, object? param) =>
        QueryFirstAsync<T>(Sql.Text(sql, param));

    public Task<T> QueryFirstInterpolatedAsync<T>(FormattableString sql) =>
        QueryFirstAsync<T>(Sql.Interpolated(sql));

    public Task<T> QueryFirstAsync<T>(string sql, CancellationToken cancellationToken) =>
        QueryFirstAsync<T>(Sql.Text(sql), cancellationToken: cancellationToken);

    public Task<T> QueryFirstAsync<T>(string sql, object? param, CancellationToken cancellationToken) =>
        QueryFirstAsync<T>(Sql.Text(sql, param), cancellationToken: cancellationToken);

    public Task<T> QueryFirstInterpolatedAsync<T>(FormattableString sql, CancellationToken cancellationToken) =>
        QueryFirstAsync<T>(Sql.Interpolated(sql), cancellationToken: cancellationToken);

    public T? QueryFirstOrDefault<T>(string sql, object? param = null) =>
        QueryFirstOrDefault<T>(Sql.Text(sql, param));

    public Task<T?> QueryFirstOrDefaultAsync<T>(string sql, CancellationToken cancellationToken) =>
        QueryFirstOrDefaultAsync<T>(Sql.Text(sql), cancellationToken: cancellationToken);

    public Task<T?> QueryFirstOrDefaultAsync<T>(string sql, object? param = null, CancellationToken cancellationToken = default) =>
        QueryFirstOrDefaultAsync<T>(Sql.Text(sql, param), cancellationToken: cancellationToken);

    public T QuerySingle<T>(string sql, object? param = null) =>
        QuerySingle<T>(Sql.Text(sql, param));

    public Task<T> QuerySingleAsync<T>(string sql, CancellationToken cancellationToken) =>
        QuerySingleAsync<T>(Sql.Text(sql), cancellationToken: cancellationToken);

    public Task<T> QuerySingleAsync<T>(string sql, object? param = null, CancellationToken cancellationToken = default) =>
        QuerySingleAsync<T>(Sql.Text(sql, param), cancellationToken: cancellationToken);

    public T? QuerySingleOrDefault<T>(string sql, object? param = null) =>
        QuerySingleOrDefault<T>(Sql.Text(sql, param));

    public Task<T?> QuerySingleOrDefaultAsync<T>(string sql, CancellationToken cancellationToken) =>
        QuerySingleOrDefaultAsync<T>(Sql.Text(sql), cancellationToken: cancellationToken);

    public Task<T?> QuerySingleOrDefaultAsync<T>(string sql, object? param = null, CancellationToken cancellationToken = default) =>
        QuerySingleOrDefaultAsync<T>(Sql.Text(sql, param), cancellationToken: cancellationToken);
}
