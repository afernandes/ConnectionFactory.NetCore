namespace ConnectionFactory.Tests;

public sealed class PostgreSqlFactAttribute : FactAttribute
{
    public PostgreSqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CF_TEST_POSTGRESQL")))
            Skip = "Defina CF_TEST_POSTGRESQL para executar a integração com PostgreSQL.";
    }
}
