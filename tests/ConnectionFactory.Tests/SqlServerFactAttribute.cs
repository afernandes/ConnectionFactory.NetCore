namespace ConnectionFactory.Tests;

public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CF_TEST_SQLSERVER")))
            Skip = "Defina CF_TEST_SQLSERVER para executar a integração com SQL Server.";
    }
}
