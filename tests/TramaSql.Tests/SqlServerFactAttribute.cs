namespace TramaSql.Tests;

public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TRAMASQL_TEST_SQLSERVER")))
            Skip = "Defina TRAMASQL_TEST_SQLSERVER para executar a integração com SQL Server.";
    }
}
