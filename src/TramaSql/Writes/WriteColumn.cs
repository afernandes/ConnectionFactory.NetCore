namespace TramaSql;

internal sealed record WriteColumn<T>(string Name, ColumnRole Role, Type Type, Func<T, object?> Getter)
{
    internal object? Read(T row)
    {
        var value = Getter(row);
        if (Role is ColumnRole.Key or ColumnRole.Match && value is null or DBNull)
            throw new ArgumentException($"Column '{Name}' must not be null.");
        return value;
    }
}
