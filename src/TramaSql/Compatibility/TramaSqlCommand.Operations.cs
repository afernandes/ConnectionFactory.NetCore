using System.Data;
using System.Data.Common;

namespace TramaSql;

public partial class TramaSqlCommand
{
    public IList<T> QueryForList<T>(TramaSqlCommandType cmdType, string cmdText, IEnumerable<TramaSqlParameter>? cmdParms = null) =>
        _session.Query<T>(Sql.Legacy(cmdType, cmdText, cmdParms), Options);

    public IList<T> QueryForList<T>(string cmdText, IEnumerable<TramaSqlParameter>? cmdParms = null) =>
        QueryForList<T>(TramaSqlCommandType.Text, cmdText, cmdParms);

    public IList<T> QueryForList<T>(TramaSqlCommandType cmdType, string cmdText, object? cmdParms) =>
        _session.Query<T>(Sql.Legacy(cmdType, cmdText, cmdParms), Options);

    public IList<T> QueryForList<T>(string cmdText, object? cmdParms) =>
        QueryForList<T>(TramaSqlCommandType.Text, cmdText, cmdParms);

    public async Task<IList<T>> QueryForListAsync<T>(TramaSqlCommandType cmdType, string cmdText, IEnumerable<TramaSqlParameter>? cmdParms = null) =>
        await _session.QueryAsync<T>(Sql.Legacy(cmdType, cmdText, cmdParms), Options).ConfigureAwait(false);

    public Task<IList<T>> QueryForListAsync<T>(string cmdText, IEnumerable<TramaSqlParameter>? cmdParms = null) =>
        QueryForListAsync<T>(TramaSqlCommandType.Text, cmdText, cmdParms);

    public async Task<IList<T>> QueryForListAsync<T>(TramaSqlCommandType cmdType, string cmdText, object? cmdParms) =>
        await _session.QueryAsync<T>(Sql.Legacy(cmdType, cmdText, cmdParms), Options).ConfigureAwait(false);

    public Task<IList<T>> QueryForListAsync<T>(string cmdText, object? cmdParms) =>
        QueryForListAsync<T>(TramaSqlCommandType.Text, cmdText, cmdParms);

    public T? QueryForObject<T>(TramaSqlCommandType cmdType, string cmdText, IEnumerable<TramaSqlParameter>? cmdParms = null) =>
        _session.QueryFirstOrDefault<T>(Sql.Legacy(cmdType, cmdText, cmdParms), Options);

    public T? QueryForObject<T>(string cmdText, IEnumerable<TramaSqlParameter>? cmdParms = null) =>
        QueryForObject<T>(TramaSqlCommandType.Text, cmdText, cmdParms);

    public T? QueryForObject<T>(TramaSqlCommandType cmdType, string cmdText, object? cmdParms) =>
        _session.QueryFirstOrDefault<T>(Sql.Legacy(cmdType, cmdText, cmdParms), Options);

    public T? QueryForObject<T>(string cmdText, object? cmdParms) =>
        QueryForObject<T>(TramaSqlCommandType.Text, cmdText, cmdParms);

    public Task<T?> QueryForObjectAsync<T>(TramaSqlCommandType cmdType, string cmdText, IEnumerable<TramaSqlParameter>? cmdParms = null) =>
        _session.QueryFirstOrDefaultAsync<T>(Sql.Legacy(cmdType, cmdText, cmdParms), Options);

    public Task<T?> QueryForObjectAsync<T>(string cmdText, IEnumerable<TramaSqlParameter>? cmdParms = null) =>
        QueryForObjectAsync<T>(TramaSqlCommandType.Text, cmdText, cmdParms);

    public Task<T?> QueryForObjectAsync<T>(TramaSqlCommandType cmdType, string cmdText, object? cmdParms) =>
        _session.QueryFirstOrDefaultAsync<T>(Sql.Legacy(cmdType, cmdText, cmdParms), Options);

    public Task<T?> QueryForObjectAsync<T>(string cmdText, object? cmdParms) =>
        QueryForObjectAsync<T>(TramaSqlCommandType.Text, cmdText, cmdParms);

    public int ExecuteNonQuery(TramaSqlCommandType cmdType, string cmdText, IEnumerable<TramaSqlParameter>? cmdParms = null) =>
        _session.Execute(Sql.Legacy(cmdType, cmdText, cmdParms), Options);

    public int ExecuteNonQuery(TramaSqlCommandType cmdType, string cmdText, object? cmdParms) =>
        _session.Execute(Sql.Legacy(cmdType, cmdText, cmdParms), Options);

    public Task<int> ExecuteNonQueryAsync(TramaSqlCommandType cmdType, string cmdText, IEnumerable<TramaSqlParameter>? cmdParms = null) =>
        _session.ExecuteAsync(Sql.Legacy(cmdType, cmdText, cmdParms), Options);

    public Task<int> ExecuteNonQueryAsync(TramaSqlCommandType cmdType, string cmdText, object? cmdParms) =>
        _session.ExecuteAsync(Sql.Legacy(cmdType, cmdText, cmdParms), Options);

    public T ExecuteScalar<T>(TramaSqlCommandType cmdType, string cmdText, IEnumerable<TramaSqlParameter>? cmdParms = null) =>
        Scalar<T>(Sql.Legacy(cmdType, cmdText, cmdParms));

    public T ExecuteScalar<T>(TramaSqlCommandType cmdType, string cmdText, object? cmdParms) =>
        Scalar<T>(Sql.Legacy(cmdType, cmdText, cmdParms));

    public Task<T> ExecuteScalarAsync<T>(TramaSqlCommandType cmdType, string cmdText, IEnumerable<TramaSqlParameter>? cmdParms = null) =>
        ScalarAsync<T>(Sql.Legacy(cmdType, cmdText, cmdParms));

    public Task<T> ExecuteScalarAsync<T>(TramaSqlCommandType cmdType, string cmdText, object? cmdParms) =>
        ScalarAsync<T>(Sql.Legacy(cmdType, cmdText, cmdParms));

    public IDataReader ExecuteReader(TramaSqlCommandType cmdType, string cmdText, IEnumerable<TramaSqlParameter>? cmdParms = null) =>
        Reader(Sql.Legacy(cmdType, cmdText, cmdParms));

    public IDataReader ExecuteReader(TramaSqlCommandType cmdType, string cmdText, object? cmdParms) =>
        Reader(Sql.Legacy(cmdType, cmdText, cmdParms));

    public Task<DbDataReader> ExecuteReaderAsync(TramaSqlCommandType cmdType, string cmdText, IEnumerable<TramaSqlParameter>? cmdParms = null) =>
        ReaderAsync(Sql.Legacy(cmdType, cmdText, cmdParms));

    public Task<DbDataReader> ExecuteReaderAsync(TramaSqlCommandType cmdType, string cmdText, object? cmdParms) =>
        ReaderAsync(Sql.Legacy(cmdType, cmdText, cmdParms));

    public IList<dynamic> QueryForList(TramaSqlCommandType cmdType, string cmdText, IEnumerable<TramaSqlParameter>? cmdParms = null) =>
        DynamicList(Sql.Legacy(cmdType, cmdText, cmdParms));

    public IList<dynamic> QueryForList(string cmdText, IEnumerable<TramaSqlParameter>? cmdParms = null) =>
        QueryForList(TramaSqlCommandType.Text, cmdText, cmdParms);

    public IList<dynamic> QueryForList(TramaSqlCommandType cmdType, string cmdText, object? cmdParms) =>
        DynamicList(Sql.Legacy(cmdType, cmdText, cmdParms));

    public IList<dynamic> QueryForList(string cmdText, object? cmdParms) =>
        QueryForList(TramaSqlCommandType.Text, cmdText, cmdParms);

    public dynamic? QueryForObject(TramaSqlCommandType cmdType, string cmdText, IEnumerable<TramaSqlParameter>? cmdParms = null) =>
        DynamicObject(Sql.Legacy(cmdType, cmdText, cmdParms));

    public dynamic? QueryForObject(string cmdText, IEnumerable<TramaSqlParameter>? cmdParms = null) =>
        QueryForObject(TramaSqlCommandType.Text, cmdText, cmdParms);

    public dynamic? QueryForObject(TramaSqlCommandType cmdType, string cmdText, object? cmdParms) =>
        DynamicObject(Sql.Legacy(cmdType, cmdText, cmdParms));

    public dynamic? QueryForObject(string cmdText, object? cmdParms) =>
        QueryForObject(TramaSqlCommandType.Text, cmdText, cmdParms);

    public dynamic? ExecuteScalar(TramaSqlCommandType cmdType, string cmdText, IEnumerable<TramaSqlParameter>? cmdParms = null) =>
        ScalarObject(Sql.Legacy(cmdType, cmdText, cmdParms));

    public dynamic? ExecuteScalar(TramaSqlCommandType cmdType, string cmdText, object? cmdParms) =>
        ScalarObject(Sql.Legacy(cmdType, cmdText, cmdParms));
}
