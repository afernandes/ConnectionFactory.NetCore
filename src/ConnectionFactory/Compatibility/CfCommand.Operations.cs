using System.Data;
using System.Data.Common;

namespace ConnectionFactory;

public partial class CfCommand
{
    public IList<T> QueryForList<T>(CfCommandType cmdType, string cmdText, IEnumerable<CfParameter>? cmdParms = null) =>
        _session.Query<T>(Sql.Legacy(cmdType, cmdText, cmdParms), Options);

    public IList<T> QueryForList<T>(string cmdText, IEnumerable<CfParameter>? cmdParms = null) =>
        QueryForList<T>(CfCommandType.Text, cmdText, cmdParms);

    public IList<T> QueryForList<T>(CfCommandType cmdType, string cmdText, object? cmdParms) =>
        _session.Query<T>(Sql.Legacy(cmdType, cmdText, cmdParms), Options);

    public IList<T> QueryForList<T>(string cmdText, object? cmdParms) =>
        QueryForList<T>(CfCommandType.Text, cmdText, cmdParms);

    public async Task<IList<T>> QueryForListAsync<T>(CfCommandType cmdType, string cmdText, IEnumerable<CfParameter>? cmdParms = null) =>
        await _session.QueryAsync<T>(Sql.Legacy(cmdType, cmdText, cmdParms), Options).ConfigureAwait(false);

    public Task<IList<T>> QueryForListAsync<T>(string cmdText, IEnumerable<CfParameter>? cmdParms = null) =>
        QueryForListAsync<T>(CfCommandType.Text, cmdText, cmdParms);

    public async Task<IList<T>> QueryForListAsync<T>(CfCommandType cmdType, string cmdText, object? cmdParms) =>
        await _session.QueryAsync<T>(Sql.Legacy(cmdType, cmdText, cmdParms), Options).ConfigureAwait(false);

    public Task<IList<T>> QueryForListAsync<T>(string cmdText, object? cmdParms) =>
        QueryForListAsync<T>(CfCommandType.Text, cmdText, cmdParms);

    public T? QueryForObject<T>(CfCommandType cmdType, string cmdText, IEnumerable<CfParameter>? cmdParms = null) =>
        _session.QueryFirstOrDefault<T>(Sql.Legacy(cmdType, cmdText, cmdParms), Options);

    public T? QueryForObject<T>(string cmdText, IEnumerable<CfParameter>? cmdParms = null) =>
        QueryForObject<T>(CfCommandType.Text, cmdText, cmdParms);

    public T? QueryForObject<T>(CfCommandType cmdType, string cmdText, object? cmdParms) =>
        _session.QueryFirstOrDefault<T>(Sql.Legacy(cmdType, cmdText, cmdParms), Options);

    public T? QueryForObject<T>(string cmdText, object? cmdParms) =>
        QueryForObject<T>(CfCommandType.Text, cmdText, cmdParms);

    public Task<T?> QueryForObjectAsync<T>(CfCommandType cmdType, string cmdText, IEnumerable<CfParameter>? cmdParms = null) =>
        _session.QueryFirstOrDefaultAsync<T>(Sql.Legacy(cmdType, cmdText, cmdParms), Options);

    public Task<T?> QueryForObjectAsync<T>(string cmdText, IEnumerable<CfParameter>? cmdParms = null) =>
        QueryForObjectAsync<T>(CfCommandType.Text, cmdText, cmdParms);

    public Task<T?> QueryForObjectAsync<T>(CfCommandType cmdType, string cmdText, object? cmdParms) =>
        _session.QueryFirstOrDefaultAsync<T>(Sql.Legacy(cmdType, cmdText, cmdParms), Options);

    public Task<T?> QueryForObjectAsync<T>(string cmdText, object? cmdParms) =>
        QueryForObjectAsync<T>(CfCommandType.Text, cmdText, cmdParms);

    public int ExecuteNonQuery(CfCommandType cmdType, string cmdText, IEnumerable<CfParameter>? cmdParms = null) =>
        _session.Execute(Sql.Legacy(cmdType, cmdText, cmdParms), Options);

    public int ExecuteNonQuery(CfCommandType cmdType, string cmdText, object? cmdParms) =>
        _session.Execute(Sql.Legacy(cmdType, cmdText, cmdParms), Options);

    public Task<int> ExecuteNonQueryAsync(CfCommandType cmdType, string cmdText, IEnumerable<CfParameter>? cmdParms = null) =>
        _session.ExecuteAsync(Sql.Legacy(cmdType, cmdText, cmdParms), Options);

    public Task<int> ExecuteNonQueryAsync(CfCommandType cmdType, string cmdText, object? cmdParms) =>
        _session.ExecuteAsync(Sql.Legacy(cmdType, cmdText, cmdParms), Options);

    public T ExecuteScalar<T>(CfCommandType cmdType, string cmdText, IEnumerable<CfParameter>? cmdParms = null) =>
        Scalar<T>(Sql.Legacy(cmdType, cmdText, cmdParms));

    public T ExecuteScalar<T>(CfCommandType cmdType, string cmdText, object? cmdParms) =>
        Scalar<T>(Sql.Legacy(cmdType, cmdText, cmdParms));

    public Task<T> ExecuteScalarAsync<T>(CfCommandType cmdType, string cmdText, IEnumerable<CfParameter>? cmdParms = null) =>
        ScalarAsync<T>(Sql.Legacy(cmdType, cmdText, cmdParms));

    public Task<T> ExecuteScalarAsync<T>(CfCommandType cmdType, string cmdText, object? cmdParms) =>
        ScalarAsync<T>(Sql.Legacy(cmdType, cmdText, cmdParms));

    public IDataReader ExecuteReader(CfCommandType cmdType, string cmdText, IEnumerable<CfParameter>? cmdParms = null) =>
        Reader(Sql.Legacy(cmdType, cmdText, cmdParms));

    public IDataReader ExecuteReader(CfCommandType cmdType, string cmdText, object? cmdParms) =>
        Reader(Sql.Legacy(cmdType, cmdText, cmdParms));

    public Task<DbDataReader> ExecuteReaderAsync(CfCommandType cmdType, string cmdText, IEnumerable<CfParameter>? cmdParms = null) =>
        ReaderAsync(Sql.Legacy(cmdType, cmdText, cmdParms));

    public Task<DbDataReader> ExecuteReaderAsync(CfCommandType cmdType, string cmdText, object? cmdParms) =>
        ReaderAsync(Sql.Legacy(cmdType, cmdText, cmdParms));

    public IList<dynamic> QueryForList(CfCommandType cmdType, string cmdText, IEnumerable<CfParameter>? cmdParms = null) =>
        DynamicList(Sql.Legacy(cmdType, cmdText, cmdParms));

    public IList<dynamic> QueryForList(string cmdText, IEnumerable<CfParameter>? cmdParms = null) =>
        QueryForList(CfCommandType.Text, cmdText, cmdParms);

    public IList<dynamic> QueryForList(CfCommandType cmdType, string cmdText, object? cmdParms) =>
        DynamicList(Sql.Legacy(cmdType, cmdText, cmdParms));

    public IList<dynamic> QueryForList(string cmdText, object? cmdParms) =>
        QueryForList(CfCommandType.Text, cmdText, cmdParms);

    public dynamic? QueryForObject(CfCommandType cmdType, string cmdText, IEnumerable<CfParameter>? cmdParms = null) =>
        DynamicObject(Sql.Legacy(cmdType, cmdText, cmdParms));

    public dynamic? QueryForObject(string cmdText, IEnumerable<CfParameter>? cmdParms = null) =>
        QueryForObject(CfCommandType.Text, cmdText, cmdParms);

    public dynamic? QueryForObject(CfCommandType cmdType, string cmdText, object? cmdParms) =>
        DynamicObject(Sql.Legacy(cmdType, cmdText, cmdParms));

    public dynamic? QueryForObject(string cmdText, object? cmdParms) =>
        QueryForObject(CfCommandType.Text, cmdText, cmdParms);

    public dynamic? ExecuteScalar(CfCommandType cmdType, string cmdText, IEnumerable<CfParameter>? cmdParms = null) =>
        ScalarObject(Sql.Legacy(cmdType, cmdText, cmdParms));

    public dynamic? ExecuteScalar(CfCommandType cmdType, string cmdText, object? cmdParms) =>
        ScalarObject(Sql.Legacy(cmdType, cmdText, cmdParms));
}
