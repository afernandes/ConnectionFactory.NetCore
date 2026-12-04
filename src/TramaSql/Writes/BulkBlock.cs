namespace TramaSql;

/// <summary>Column values are snapshots, valid only for the duration of the provider call.</summary>
public sealed class BulkBlock
{
    private readonly List<object?[]> _rows = [];
    internal BulkBlock(string table, string? schema, string[] names, Type[] types)
    {
        Table = table;
        Schema = schema;
        Columns = Array.AsReadOnly(names);
        FieldTypes = Array.AsReadOnly(types);
    }

    public string Table { get; }
    public string? Schema { get; }
    public IReadOnlyList<string> Columns { get; }
    public IReadOnlyList<Type> FieldTypes { get; }
    public int Count { get; private set; }
    public System.Data.Common.DbDataReader CreateReader() => new BulkBlockReader(this);
    public object? this[int row, int column] => row < Count ? _rows[row][column] : throw new IndexOutOfRangeException();

    internal object?[] AllocateRow()
    {
        if (Count == _rows.Count) _rows.Add(new object?[Columns.Count]);
        return _rows[Count++];
    }

    internal void Clear()
    {
        for (int i = 0; i < Count; i++) Array.Clear(_rows[i]);
        Count = 0;
    }
}
