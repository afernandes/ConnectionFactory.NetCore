namespace TramaSql.Tests;

/// <summary>Decide de onde vem o PostgreSQL da suíte: conexão configurada ou contêiner descartável.</summary>
public static class PostgreSqlEnvironment
{
    public const string ConnectionStringVariable = "TRAMASQL_TEST_POSTGRESQL";
    public const string TestcontainersVariable = "TRAMASQL_TEST_TESTCONTAINERS";

    public static string? ConfiguredConnectionString =>
        Environment.GetEnvironmentVariable(ConnectionStringVariable) is { } value && !string.IsNullOrWhiteSpace(value) ? value : null;

    public static bool UsesTestcontainers =>
        ConfiguredConnectionString is null &&
        Environment.GetEnvironmentVariable(TestcontainersVariable) is { } flag &&
        (flag == "1" || flag.Equals("true", StringComparison.OrdinalIgnoreCase));

    public static bool IsAvailable => ConfiguredConnectionString is not null || UsesTestcontainers;
}
