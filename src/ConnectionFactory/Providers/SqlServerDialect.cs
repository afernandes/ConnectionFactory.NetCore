namespace ConnectionFactory;

public class SqlServerDialect : GenericDialect, IIdentityDialect
{
    public new static readonly SqlServerDialect Instance = new();

    public override string GetLastIdentitySql() => "; SELECT SCOPE_IDENTITY();";
}
