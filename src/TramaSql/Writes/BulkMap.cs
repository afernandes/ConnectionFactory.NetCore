namespace TramaSql;

public static class BulkMap
{
    public static BulkMap<T> For<T>() => new();

    internal static string Identifier(string value, bool table = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        var name = table && value.StartsWith('#') ? value.AsSpan(1) : value.AsSpan();
        if (name.IsEmpty || value.Length > 63 || !(char.IsAsciiLetter(name[0]) || name[0] == '_'))
            throw new ArgumentException("Expected a simple SQL identifier.", nameof(value));
        foreach (var ch in name)
            if (!char.IsAsciiLetterOrDigit(ch) && ch != '_')
                throw new ArgumentException("Supply simple identifiers and specify the schema separately.", nameof(value));
        return value;
    }
}
