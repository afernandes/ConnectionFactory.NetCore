using System.Data;

namespace ConnectionFactory;

internal sealed class ProjectionPlan<T>
{
    private readonly (string Name, Type? Type)[] _columns;
    private readonly bool _strict;
    private readonly Type _readerType;
    internal Func<IDataRecord, T> Read { get; }

    internal ProjectionPlan(IDataRecord schema, bool strict, Func<IDataRecord, T> read)
    {
        _strict = strict;
        _readerType = schema.GetType();
        Read = read;
        // SQLite reports the storage class of the current row. Our SQLite reader
        // converts each value individually, so that type cannot change the plan.
        bool readTypes = !SqliteStorageClass.IsSqlite(_readerType);
        _columns = new (string, Type?)[schema.FieldCount];
        for (int ordinal = 0; ordinal < _columns.Length; ordinal++)
            _columns[ordinal] = (schema.GetName(ordinal), readTypes ? schema.GetFieldType(ordinal) : null);
    }

    internal bool Matches(IDataRecord schema, bool strict)
    {
        if (strict != _strict || schema.FieldCount != _columns.Length || schema.GetType() != _readerType) return false;
        for (int index = 0; index < _columns.Length; index++)
        {
            var column = _columns[index];
            if (!string.Equals(schema.GetName(index), column.Name, StringComparison.Ordinal) ||
                (column.Type != null && schema.GetFieldType(index) != column.Type)) return false;
        }

        return true;
    }
}
