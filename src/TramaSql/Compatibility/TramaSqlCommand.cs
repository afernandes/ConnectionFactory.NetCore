using System.Data;
using System.Data.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace TramaSql;

public partial class TramaSqlCommand : IDisposable
{
    private readonly TramaSqlConnection _session;
    private readonly int? _timeout;
    private CommandLease? _lease;
    private DbDataReader? _reader;
    private bool _disposed;
    public ILogger Logger { get; set; }

    internal TramaSqlCommand(TramaSqlConnection session, int commandTimeout)
    {
        _session = session;
        Logger = session.Options.Logger ?? NullLogger.Instance;
        _timeout = commandTimeout == -1 ? null : commandTimeout;
    }

    private QueryOptions Options
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return new QueryOptions { CommandTimeout = _timeout, Logger = Logger };
        }
    }

    private T Scalar<T>(Sql sql) => _session.Run(sql, Options, "ExecuteScalar",
        static lease => ConvertScalar<T>(lease, lease.Command.ExecuteScalar()));

    private Task<T> ScalarAsync<T>(Sql sql, CancellationToken cancellationToken = default) =>
        _session.RunAsync(sql, Options, "ExecuteScalar", static async (lease, token) =>
            ConvertScalar<T>(lease, await lease.Command.ExecuteScalarAsync(token).ConfigureAwait(false)), cancellationToken);

    private static T ConvertScalar<T>(CommandLease lease, object? value)
    {
        if (value is not null and not DBNull && lease.Converters?.Reader(typeof(T)) is { } convert)
            return (T)convert(value);
        return DataValue.ConvertTo<T>(value);
    }

    private object? ScalarObject(Sql sql) => Scalar<object?>(sql);

    private DbDataReader Reader(Sql sql)
    {
        var options = Options;
        ReleaseReader();
        _session.Open();
        _lease = new CommandLease(_session, sql, options, "ExecuteReader", Logger);
        try { return _reader = _lease.Command.ExecuteReader(); }
        catch (Exception error) { _lease.Fail(error); ReleaseReader(); throw; }
    }

    private async Task<DbDataReader> ReaderAsync(Sql sql, CancellationToken cancellationToken = default)
    {
        var options = Options;
        ReleaseReader();
        await _session.OpenAsync(cancellationToken).ConfigureAwait(false);
        _lease = new CommandLease(_session, sql, options, "ExecuteReader", Logger);
        try { return _reader = await _lease.Command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false); }
        catch (Exception error)
        {
            _lease.Fail(error);
            ReleaseReader();
            cancellationToken.ThrowIfCancellationRequested();
            throw;
        }
    }

    private IList<dynamic> DynamicList(Sql sql)
    {
        using var reader = Reader(sql);
        return QueryForList(reader);
    }

    private dynamic? DynamicObject(Sql sql)
    {
        using var reader = Reader(sql);
        return QueryForObject(reader);
    }

    public static IList<T> QueryForList<T>(IDataReader dr)
    {
        try { return RowReader.List<T>(dr, false); }
        finally { dr.Close(); }
    }

    public static T? QueryForObject<T>(IDataReader dr)
    {
        try { return RowReader.One<T>(dr, false, false, false); }
        finally { dr.Close(); }
    }

    public static IList<dynamic> QueryForList(IDataReader dr)
    {
        var rows = new List<dynamic>();
        while (dr.Read()) rows.Add(dr.ToExpando());
        return rows;
    }

    public static dynamic? QueryForObject(IDataReader dr) => dr.Read() ? dr.ToExpando() : null;

    private void ReleaseReader()
    {
        try { _reader?.Dispose(); }
        finally { _reader = null; _lease?.Dispose(); _lease = null; }
    }

    public void Dispose()
    {
        _disposed = true;
        ReleaseReader();
    }
}
