namespace TramaSql.Tests;

internal sealed class WriteDialect : GenericDialect, IMappedWriteDialect
{
    public override string ParameterPrefix => ":";

    public MappedStatement BuildWrite(BulkOperation operation, string table, string? schema,
        IReadOnlyList<WriteField> fields, string? returnedColumn)
    {
        if (operation != BulkOperation.Upsert || schema != null || returnedColumn != null)
            throw new NotSupportedException();
        var key = fields.Single(c => c.Role == ColumnRole.Key);
        var value = fields.Single(c => c.Role == ColumnRole.Mutable);
        return new MappedStatement(
            $"INSERT INTO [{table}] ([{key.Name}], [{value.Name}]) VALUES ({key.Parameter}, {value.Parameter}) " +
            $"ON CONFLICT ([{key.Name}]) DO UPDATE SET [{value.Name}]=excluded.[{value.Name}]+1",
            $"SELECT [{key.Name}], [{value.Name}] FROM [{table}] WHERE 1=0");
    }
}
