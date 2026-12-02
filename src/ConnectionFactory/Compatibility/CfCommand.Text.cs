namespace ConnectionFactory;

public partial class CfCommand
{
    public IEnumerable<T> Query<T>(string sql, object? param = null) =>
        _session.Query<T>(Sql.Text(sql, param), Options);

    public IEnumerable<T> Query<T>(FormattableString sql) =>
        _session.Query<T>(Sql.Interpolated(sql), Options);

    public T QueryFirst<T>(string sql, object? param = null) =>
        _session.QueryFirst<T>(Sql.Text(sql, param), Options);

    public T QueryFirst<T>(FormattableString sql) =>
        _session.QueryFirst<T>(Sql.Interpolated(sql), Options);

    public int Execute(string sql, object? param = null) =>
        _session.Execute(Sql.Text(sql, param), Options);

    public int Execute(FormattableString sql) =>
        _session.Execute(Sql.Interpolated(sql), Options);

    public IList<T> QueryInterpolated<T>(FormattableString cmdText) =>
        _session.Query<T>(Sql.Interpolated(cmdText), Options);

    public T QueryFirstInterpolated<T>(FormattableString cmdText) =>
        _session.QueryFirst<T>(Sql.Interpolated(cmdText), Options);

    public int ExecuteInterpolated(FormattableString cmdText) =>
        _session.Execute(Sql.Interpolated(cmdText), Options);

    public IList<T> QueryForList<T>(FormattableString cmdText) =>
        _session.Query<T>(Sql.Interpolated(cmdText), Options);

    public async Task<IEnumerable<T>> QueryAsync<T>(string sql, object? param = null) =>
        await _session.QueryAsync<T>(Sql.Text(sql, param), Options).ConfigureAwait(false);

    public async Task<IEnumerable<T>> QueryAsync<T>(FormattableString sql) =>
        await _session.QueryAsync<T>(Sql.Interpolated(sql), Options).ConfigureAwait(false);

    public Task<T> QueryFirstAsync<T>(string sql, object? param = null) =>
        _session.QueryFirstAsync<T>(Sql.Text(sql, param), Options);

    public Task<T> QueryFirstAsync<T>(FormattableString sql) =>
        _session.QueryFirstAsync<T>(Sql.Interpolated(sql), Options);

    public Task<int> ExecuteAsync(string sql, object? param = null) =>
        _session.ExecuteAsync(Sql.Text(sql, param), Options);

    public Task<int> ExecuteAsync(FormattableString sql) =>
        _session.ExecuteAsync(Sql.Interpolated(sql), Options);

    public async Task<IList<T>> QueryInterpolatedAsync<T>(FormattableString cmdText) =>
        await _session.QueryAsync<T>(Sql.Interpolated(cmdText), Options).ConfigureAwait(false);

    public Task<T> QueryFirstInterpolatedAsync<T>(FormattableString cmdText) =>
        _session.QueryFirstAsync<T>(Sql.Interpolated(cmdText), Options);

    public Task<int> ExecuteInterpolatedAsync(FormattableString cmdText) =>
        _session.ExecuteAsync(Sql.Interpolated(cmdText), Options);
}
