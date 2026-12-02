namespace ConnectionFactory;

public class GenericDialect : ISqlDialect
{
    public static readonly GenericDialect Instance = new();

    public virtual string ParameterPrefix => "@";

    public virtual string CreateParameterName(string name) => ParameterPrefix + name;

    public virtual string GetParameterName(string name) => FormatParameterName(this, name);

    public virtual string? EmptySetSql => null;

    internal static string FormatParameterName(ISqlDialect dialect, string name) =>
        name.StartsWith(dialect.ParameterPrefix, StringComparison.Ordinal) ? name : dialect.CreateParameterName(name);

    public virtual string GetLastIdentitySql() =>
        throw new NotSupportedException("Select a provider-specific identity strategy.");
}
