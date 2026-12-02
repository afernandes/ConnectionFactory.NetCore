using System.Data.Common;

namespace TramaSql;

public partial class TramaSqlCommand
{
    public Task<IEnumerable<T>> QueryAsync<T>(string sql, CancellationToken cancellationToken) =>
        QueryAsync<T>(sql, null, cancellationToken);

    public async Task<IEnumerable<T>> QueryAsync<T>(string sql, object? param, CancellationToken cancellationToken) =>
        await _session.QueryAsync<T>(Sql.Text(sql, param), Options, cancellationToken).ConfigureAwait(false);

    public async Task<IList<T>> QueryInterpolatedAsync<T>(FormattableString cmdText, CancellationToken cancellationToken) =>
        await _session.QueryAsync<T>(Sql.Interpolated(cmdText), Options, cancellationToken).ConfigureAwait(false);

    public Task<T> QueryFirstAsync<T>(string sql, CancellationToken cancellationToken) =>
        QueryFirstAsync<T>(sql, null, cancellationToken);

    public Task<T> QueryFirstAsync<T>(string sql, object? param, CancellationToken cancellationToken) =>
        _session.QueryFirstAsync<T>(Sql.Text(sql, param), Options, cancellationToken);

    public Task<T> QueryFirstInterpolatedAsync<T>(FormattableString cmdText, CancellationToken cancellationToken) =>
        _session.QueryFirstAsync<T>(Sql.Interpolated(cmdText), Options, cancellationToken);

    public Task<int> ExecuteAsync(string sql, CancellationToken cancellationToken) =>
        ExecuteAsync(sql, null, cancellationToken);

    public Task<int> ExecuteAsync(string sql, object? param, CancellationToken cancellationToken) =>
        _session.ExecuteAsync(Sql.Text(sql, param), Options, cancellationToken);

    public Task<int> ExecuteInterpolatedAsync(FormattableString cmdText, CancellationToken cancellationToken) =>
        _session.ExecuteAsync(Sql.Interpolated(cmdText), Options, cancellationToken);

    public Task<IList<T>> QueryForListAsync<T>(TramaSqlCommandType cmdType, string cmdText, CancellationToken cancellationToken) =>
        QueryForListAsync<T>(cmdType, cmdText, null, cancellationToken);

    public async Task<IList<T>> QueryForListAsync<T>(TramaSqlCommandType cmdType, string cmdText, object? cmdParms, CancellationToken cancellationToken) =>
        await _session.QueryAsync<T>(Sql.Legacy(cmdType, cmdText, cmdParms), Options, cancellationToken).ConfigureAwait(false);

    public Task<IList<T>> QueryForListAsync<T>(string cmdText, CancellationToken cancellationToken) =>
        QueryForListAsync<T>(TramaSqlCommandType.Text, cmdText, null, cancellationToken);

    public Task<IList<T>> QueryForListAsync<T>(string cmdText, object? cmdParms, CancellationToken cancellationToken) =>
        QueryForListAsync<T>(TramaSqlCommandType.Text, cmdText, cmdParms, cancellationToken);

    public Task<T?> QueryForObjectAsync<T>(TramaSqlCommandType cmdType, string cmdText, CancellationToken cancellationToken) =>
        QueryForObjectAsync<T>(cmdType, cmdText, null, cancellationToken);

    public Task<T?> QueryForObjectAsync<T>(TramaSqlCommandType cmdType, string cmdText, object? cmdParms, CancellationToken cancellationToken) =>
        _session.QueryFirstOrDefaultAsync<T>(Sql.Legacy(cmdType, cmdText, cmdParms), Options, cancellationToken);

    public Task<T?> QueryForObjectAsync<T>(string cmdText, CancellationToken cancellationToken) =>
        QueryForObjectAsync<T>(TramaSqlCommandType.Text, cmdText, null, cancellationToken);

    public Task<T?> QueryForObjectAsync<T>(string cmdText, object? cmdParms, CancellationToken cancellationToken) =>
        QueryForObjectAsync<T>(TramaSqlCommandType.Text, cmdText, cmdParms, cancellationToken);

    public Task<T> ExecuteScalarAsync<T>(TramaSqlCommandType cmdType, string cmdText, CancellationToken cancellationToken) =>
        ExecuteScalarAsync<T>(cmdType, cmdText, null, cancellationToken);

    public Task<T> ExecuteScalarAsync<T>(TramaSqlCommandType cmdType, string cmdText, object? cmdParms, CancellationToken cancellationToken) =>
        ScalarAsync<T>(Sql.Legacy(cmdType, cmdText, cmdParms), cancellationToken);

    public Task<int> ExecuteNonQueryAsync(TramaSqlCommandType cmdType, string cmdText, CancellationToken cancellationToken) =>
        ExecuteNonQueryAsync(cmdType, cmdText, null, cancellationToken);

    public Task<int> ExecuteNonQueryAsync(TramaSqlCommandType cmdType, string cmdText, object? cmdParms, CancellationToken cancellationToken) =>
        _session.ExecuteAsync(Sql.Legacy(cmdType, cmdText, cmdParms), Options, cancellationToken);

    public Task<DbDataReader> ExecuteReaderAsync(TramaSqlCommandType cmdType, string cmdText, CancellationToken cancellationToken) =>
        ExecuteReaderAsync(cmdType, cmdText, null, cancellationToken);

    public Task<DbDataReader> ExecuteReaderAsync(TramaSqlCommandType cmdType, string cmdText, object? cmdParms, CancellationToken cancellationToken) =>
        ReaderAsync(Sql.Legacy(cmdType, cmdText, cmdParms), cancellationToken);
}
