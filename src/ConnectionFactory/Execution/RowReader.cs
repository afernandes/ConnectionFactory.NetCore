using System.Data;
using System.Data.Common;

namespace ConnectionFactory;

internal static class RowReader
{
    internal static List<T> List<T>(IDataReader reader, bool strict, TypeConverters? converters = null)
    {
        var result = new List<T>();
        var map = RowMapper<T>.Get(reader, strict, converters);
        while (reader.Read()) result.Add(map(reader));
        return result;
    }

    internal static async Task<List<T>> ListAsync<T>(DbDataReader reader, bool strict, CancellationToken token, TypeConverters? converters = null)
    {
        var result = new List<T>();
        var map = RowMapper<T>.Get(reader, strict, converters);
        while (await reader.ReadAsync(token).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            result.Add(map(reader));
        }
        return result;
    }

    internal static T? One<T>(IDataReader reader, bool strict, bool required, bool single, TypeConverters? converters = null)
    {
        var map = strict ? RowMapper<T>.Get(reader, true, converters) : null;
        if (!reader.Read()) return Empty<T>(required);
        T value = (map ?? RowMapper<T>.Get(reader, false, converters))(reader);
        if (single && reader.Read()) throw new InvalidOperationException("Expected one row, found multiple rows.");
        return value;
    }

    internal static async Task<T?> OneAsync<T>(DbDataReader reader, bool strict, bool required, bool single, CancellationToken token, TypeConverters? converters = null)
    {
        token.ThrowIfCancellationRequested();
        var map = strict ? RowMapper<T>.Get(reader, true, converters) : null;
        if (!await reader.ReadAsync(token).ConfigureAwait(false)) return Empty<T>(required);
        T value = (map ?? RowMapper<T>.Get(reader, false, converters))(reader);
        if (single && await reader.ReadAsync(token).ConfigureAwait(false))
            throw new InvalidOperationException("Expected one row, found multiple rows.");
        return value;
    }

    private static T? Empty<T>(bool required) => required
        ? throw new InvalidOperationException("Expected a row, found none.") : default;
}
