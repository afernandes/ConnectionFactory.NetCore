namespace TramaSql;

/// <summary>Optional SQL generation for a provider. The dialect is trusted code and must enforce unique key semantics.</summary>
public interface IMappedWriteDialect : ISqlDialect
{
    MappedStatement BuildWrite(BulkOperation operation, string table, string? schema,
        IReadOnlyList<WriteField> fields, string? returnedColumn);
}
