namespace ConnectionFactory;

public interface ISqlDialect
{
    string ParameterPrefix { get; }
    string CreateParameterName(string name);
    /// <summary>Returns the name stored in the ADO.NET parameter collection.</summary>
    string GetParameterName(string name) => GenericDialect.FormatParameterName(this, name);

    /// <summary>A parenthesized zero-row subquery for IN lists, or null to use a typed parameter.</summary>
    string? EmptySetSql => null;
    /// <summary>Legacy entry point. Providers can expose identity retrieval through IIdentityDialect.</summary>
    string GetLastIdentitySql() => this is IIdentityDialect identity
        ? identity.GetLastIdentitySql()
        : throw new NotSupportedException("Select a provider-specific identity strategy.");
}
