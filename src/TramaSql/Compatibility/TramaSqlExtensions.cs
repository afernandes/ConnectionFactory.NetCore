using System.Data;
using System.Data.Common;
using System.Dynamic;

namespace TramaSql;

public static class TramaSqlExtensions
{
    public static dynamic ToExpando(this IDataReader reader)
    {
        IDictionary<string, object?> row = new ExpandoObject();
        for (int i = 0; i < reader.FieldCount; i++)
            row.Add(reader.GetName(i), reader.IsDBNull(i) ? null : reader.GetValue(i));
        return row;
    }

    public static IList<T> QueryForList<T>(this DbConnection db, string cmdText, object? cmdParms, int commandTimeout = -1)
    {
        using var session = new TramaSqlConnection(db, null, leaveOpen: true);
        using var command = session.CreateTramaSqlCommand(commandTimeout);
        return command.QueryForList<T>(cmdText, cmdParms);
    }

    public static IList<dynamic> QueryForList(this DbConnection db, string cmdText, object? cmdParms, int commandTimeout = -1)
    {
        using var session = new TramaSqlConnection(db, null, leaveOpen: true);
        using var command = session.CreateTramaSqlCommand(commandTimeout);
        return command.QueryForList(cmdText, cmdParms);
    }

    public static T? QueryForObject<T>(this DbConnection db, string cmdText, object? cmdParms, int commandTimeout = -1)
    {
        using var session = new TramaSqlConnection(db, null, leaveOpen: true);
        using var command = session.CreateTramaSqlCommand(commandTimeout);
        return command.QueryForObject<T>(cmdText, cmdParms);
    }

    public static dynamic? QueryForObject(this DbConnection db, string cmdText, object? cmdParms, int commandTimeout = -1)
    {
        using var session = new TramaSqlConnection(db, null, leaveOpen: true);
        using var command = session.CreateTramaSqlCommand(commandTimeout);
        return command.QueryForObject(cmdText, cmdParms);
    }
}
