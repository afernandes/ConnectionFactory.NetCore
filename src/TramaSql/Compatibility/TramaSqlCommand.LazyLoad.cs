using System.Data;

namespace TramaSql;

public partial class TramaSqlCommand
{
    public IEnumerable<IDataReader> LazyLoad(TramaSqlCommandType cmdType, string cmdText, IEnumerable<TramaSqlParameter>? cmdParms = null) =>
        LazyLoad(cmdType, cmdText, (object?)cmdParms);

    public IEnumerable<IDataReader> LazyLoad(TramaSqlCommandType cmdType, string cmdText, object? cmdParms)
    {
        var options = Options;
        bool close = _session.State == ConnectionState.Closed;
        _session.Open();
        try
        {
            using var lease = new CommandLease(_session, Sql.Legacy(cmdType, cmdText, cmdParms), options, "LazyLoad", Logger);
            using var reader = lease.Command.ExecuteReader();
            while (reader.Read()) yield return reader;
        }
        finally { if (close) _session.Connection.Close(); }
    }

    public IEnumerable<T> LazyLoadForObjects<T>(TramaSqlCommandType cmdType, string cmdText, IEnumerable<TramaSqlParameter>? cmdParms = null) =>
        LazyLoadForObjects<T>(cmdType, cmdText, (object?)cmdParms);

    public IEnumerable<T> LazyLoadForObjects<T>(TramaSqlCommandType cmdType, string cmdText, object? cmdParms)
    {
        Func<IDataRecord, T>? map = null;
        foreach (var row in LazyLoad(cmdType, cmdText, cmdParms))
        {
            map ??= RowMapper<T>.Get(row, _session.Options.StrictMapping, _session.Options.Converters);
            yield return map(row);
        }
    }

    public static IEnumerable<T> LazyLoadForObjects<T>(IEnumerable<IDataReader> dr)
    {
        foreach (var row in dr)
        {
            if (row == null) continue;
            // An external iterator can advance the same reader to a different result set.
            yield return RowMapper<T>.For(row, false)(row);
        }
    }

    public IEnumerable<dynamic> LazyLoadForObjects(TramaSqlCommandType cmdType, string cmdText, IEnumerable<TramaSqlParameter>? cmdParms = null) =>
        LazyLoadForObjects(LazyLoad(cmdType, cmdText, cmdParms));

    public IEnumerable<dynamic> LazyLoadForObjects(TramaSqlCommandType cmdType, string cmdText, object? cmdParms) =>
        LazyLoadForObjects(LazyLoad(cmdType, cmdText, cmdParms));

    public static IEnumerable<dynamic> LazyLoadForObjects(IEnumerable<IDataReader> dr) =>
        dr.Where(row => row != null).Select(row => row.ToExpando());
}
