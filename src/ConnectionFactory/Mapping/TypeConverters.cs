using System.Collections.Immutable;

namespace ConnectionFactory;

/// <summary>Immutable, session-scoped conversions between domain and provider values.</summary>
public sealed class TypeConverters
{
    private readonly ImmutableDictionary<Type, (Func<object, object> Read, Func<object, object> Write)> _entries;

    public static TypeConverters Empty { get; } = new(ImmutableDictionary<Type, (Func<object, object>, Func<object, object>)>.Empty);

    private TypeConverters(ImmutableDictionary<Type, (Func<object, object>, Func<object, object>)> entries) =>
        _entries = entries;

    public TypeConverters With<T>(Func<object, T> read, Func<T, object> write) where T : notnull
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(write);
        return new(_entries.SetItem(typeof(T), (value => read(value), value => write((T)value))));
    }

    internal Func<object, object>? Reader(Type type) =>
        _entries.TryGetValue(Nullable.GetUnderlyingType(type) ?? type, out var entry) ? entry.Read : null;

    internal object ToProvider(object value) =>
        _entries.TryGetValue(value.GetType(), out var entry) ? entry.Write(value) : value;
}
