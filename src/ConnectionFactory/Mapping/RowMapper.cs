using System.Data;

namespace ConnectionFactory;

internal static class RowMapper<T>
{
    private static readonly ProjectionCache<T> Default = new(null);

    internal static Func<IDataRecord, T> For(IDataRecord reader, bool strict) => Default.For(reader, strict);

    internal static Func<IDataRecord, T> Get(IDataRecord reader, bool strict, TypeConverters? converters) =>
        converters is null ? For(reader, strict) : ScopedProjectionCache<T>.Plans.GetValue(converters, static registry => new ProjectionCache<T>(registry)).For(reader, strict);
}
