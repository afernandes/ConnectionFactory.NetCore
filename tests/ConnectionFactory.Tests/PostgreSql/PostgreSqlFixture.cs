using Npgsql;
using Testcontainers.PostgreSql;

namespace ConnectionFactory.Tests;

/// <summary>
/// Fornece uma única instância de PostgreSQL para a coleção. Usa a conexão configurada quando existir;
/// caso contrário, sobe um contêiner descartável via Testcontainers se ele estiver habilitado.
/// </summary>
public sealed class PostgreSqlFixture : IAsyncLifetime
{
    public const string Image = "postgres:18-alpine";

    private PostgreSqlContainer? _container;
    private string? _connectionString;

    public string ConnectionString =>
        _connectionString ?? throw new InvalidOperationException("PostgreSQL não está disponível para esta execução.");

    public NpgsqlConnection CreateConnection() => new(ConnectionString);

    public async Task InitializeAsync()
    {
        _connectionString = PostgreSqlEnvironment.ConfiguredConnectionString;
        if (_connectionString is not null || !PostgreSqlEnvironment.UsesTestcontainers) return;

        _container = new PostgreSqlBuilder(Image).Build();
        await _container.StartAsync();
        _connectionString = _container.GetConnectionString();
    }

    public async Task DisposeAsync()
    {
        if (_container is not null) await _container.DisposeAsync();
    }
}
