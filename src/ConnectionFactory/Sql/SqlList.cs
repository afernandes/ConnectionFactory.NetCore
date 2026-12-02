using System.Collections;

namespace ConnectionFactory;

public sealed class SqlList
{
    internal SqlList(IEnumerable values)
    {
        ArgumentNullException.ThrowIfNull(values);
        Values = values.Cast<object?>().ToArray();
        if (Values.Count == 0)
            EmptySetParameter = CreateEmptySetParameter(values.GetType());
    }

    internal IReadOnlyList<object?> Values { get; }

    // A zero-row SELECT still needs a column type. Give the driver a value of the same
    // CLR type it would infer from a populated list; the WHERE clause discards the row.
    internal object? EmptySetParameter { get; }

    private static object? CreateEmptySetParameter(Type collectionType)
    {
        var element = collectionType.IsArray ? collectionType.GetElementType() : collectionType.GetInterfaces()
            .FirstOrDefault(contract => contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            ?.GetGenericArguments()[0];
        if (element == null) return null;
        element = Nullable.GetUnderlyingType(element) ?? element;
        if (element == typeof(string)) return string.Empty;
        if (element == typeof(byte[])) return Array.Empty<byte>();
        if (element == typeof(char)) return ' ';
        // Use a date representable by native types such as SQL Server datetime.
        if (element == typeof(DateTime)) return DateTime.UnixEpoch;
        if (element == typeof(DateTimeOffset)) return DateTimeOffset.UnixEpoch;
        // Read default(T) without invoking a user-defined struct constructor.
        return element.IsValueType ? Array.CreateInstance(element, 1).GetValue(0) : null;
    }
}
