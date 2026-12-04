namespace TramaSql;

/// <summary>Immutable, explicit projection. Columns omitted from the map are never written.</summary>
public sealed class BulkMap<T>
{
    internal string? TableName { get; }
    internal string? Schema { get; }
    internal string? ReturnedColumn { get; }
    internal WriteColumn<T>[] Columns { get; }
    private BulkSql<T>? _lastPlan;

    internal BulkSql<T> Plan(TramaSqlConnection session, BulkOperation operation)
    {
        // Cache only standard immutable dialects. Never retain a connection or a custom session policy.
        if (session.Dialect != session.Provider.Dialect) return new BulkSql<T>(session, this, operation);
        var plan = Volatile.Read(ref _lastPlan);
        if (plan?.Operation == operation && plan.Driver == session.Connection.GetType()) return plan;
        plan = new BulkSql<T>(session, this, operation);
        Volatile.Write(ref _lastPlan, plan);
        return plan;
    }

    internal BulkMap(string? table = null, string? schema = null, WriteColumn<T>[]? columns = null, string? returned = null)
    {
        TableName = table;
        Schema = schema;
        Columns = columns ?? [];
        ReturnedColumn = returned;
    }

    public BulkMap<T> Table(string name, string? schema = null) =>
        new(BulkMap.Identifier(name, true), schema == null ? null : BulkMap.Identifier(schema), Columns, ReturnedColumn);

    public BulkMap<T> Returning(string column) =>
        new(TableName, Schema, Columns, BulkMap.Identifier(column));

    public BulkMap<T> Key<TValue>(Func<T, TValue> getter, string name) => Add(getter, name, ColumnRole.Key);
    public BulkMap<T> Column<TValue>(Func<T, TValue> getter, string name) => Add(getter, name, ColumnRole.Mutable);
    public BulkMap<T> InsertOnly<TValue>(Func<T, TValue> getter, string name) => Add(getter, name, ColumnRole.InsertOnly);
    public BulkMap<T> Match<TValue>(Func<T, TValue> getter, string name) => Add(getter, name, ColumnRole.Match);

    private BulkMap<T> Add<TValue>(Func<T, TValue> getter, string name, ColumnRole role)
    {
        ArgumentNullException.ThrowIfNull(getter);
        BulkMap.Identifier(name);
        if (Columns.Any(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException($"Duplicate column '{name}'.", nameof(name));
        var column = new WriteColumn<T>(name, role, Nullable.GetUnderlyingType(typeof(TValue)) ?? typeof(TValue),
            row => getter(row));
        return new(TableName, Schema, [.. Columns, column], ReturnedColumn);
    }
}
