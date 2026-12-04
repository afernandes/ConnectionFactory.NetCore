namespace TramaSql.Tests;

public sealed class WriteDatabaseFactAttribute : FactAttribute
{
    public WriteDatabaseFactAttribute(string database)
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TRAMASQL_TEST_" + database)))
            Skip = $"Defina TRAMASQL_TEST_{database} para executar o teste.";
    }
}
