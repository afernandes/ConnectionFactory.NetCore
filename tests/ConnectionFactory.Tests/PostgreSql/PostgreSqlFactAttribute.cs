namespace ConnectionFactory.Tests;

public sealed class PostgreSqlFactAttribute : FactAttribute
{
    public PostgreSqlFactAttribute()
    {
        if (!PostgreSqlEnvironment.IsAvailable)
            Skip = $"Defina {PostgreSqlEnvironment.ConnectionStringVariable} ou {PostgreSqlEnvironment.TestcontainersVariable}=true " +
                   "para executar a integração com PostgreSQL.";
    }
}
