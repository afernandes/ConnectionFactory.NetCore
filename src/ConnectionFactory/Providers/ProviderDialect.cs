namespace ConnectionFactory;

internal sealed class ProviderDialect(string prefix, string? emptySetSql) : GenericDialect
{
    public override string ParameterPrefix => prefix;
    public override string? EmptySetSql => emptySetSql;

    public override string GetParameterName(string name)
    {
        // DuckDB and ODP.NET use the marker in the SQL and the bare name in the collection.
        if (prefix is "$" or ":")
            return name.StartsWith(prefix, StringComparison.Ordinal) ? name[1..] : name;
        return base.GetParameterName(name);
    }
}
