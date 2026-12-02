namespace ConnectionFactory;

public class SqliteDialect : GenericDialect, IIdentityDialect
{
    public new static readonly SqliteDialect Instance = new();

    public override string GetLastIdentitySql() => "; SELECT last_insert_rowid();";
}
