using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ConnectionFactory.Tests;

public sealed class SessionRegistrationTests
{
    private static ServiceProvider Build(ServiceCollection services) =>
        services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

    [Fact]
    public async Task AddConnectionFactory_DoisEscopos_IsolaSessoesEDescartaCadaConexaoUmaVez()
    {
        var connections = new List<CountingSqliteConnection>();
        var services = new ServiceCollection();
        services.AddConnectionFactory(_ =>
        {
            var connection = new CountingSqliteConnection();
            connections.Add(connection);
            return connection;
        });
        await using var provider = Build(services);

        using (var firstScope = provider.CreateScope())
        {
            var first = firstScope.ServiceProvider.GetRequiredService<ICfConnection>();
            Assert.Same(first, firstScope.ServiceProvider.GetRequiredService<ICfConnection>());
            first.Execute(Sql.Text("CREATE TABLE pedidos (id INTEGER)"));
            await using (var secondScope = provider.CreateAsyncScope())
            {
                var second = secondScope.ServiceProvider.GetRequiredService<ICfConnection>();
                Assert.NotSame(first, second);
                Assert.Equal(0, await second.QuerySingleAsync<int>(
                    Sql.Text("SELECT COUNT(*) FROM sqlite_schema WHERE name = 'pedidos'")));
            }
            Assert.Equal(0, connections[0].DisposeCount);
            Assert.Equal(1, connections[1].DisposeCount);
        }
        Assert.All(connections, connection => Assert.Equal(1, connection.DisposeCount));
    }

    [Fact]
    public async Task CreateSession_MesmoEscopo_TransfereAoChamadorUmaConexaoPorSessao()
    {
        var connections = new List<CountingSqliteConnection>();
        var services = new ServiceCollection();
        services.AddConnectionFactory(_ =>
        {
            var connection = new CountingSqliteConnection();
            connections.Add(connection);
            return connection;
        });
        await using var provider = Build(services);
        await using var scope = provider.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<ICfConnectionFactory>();
        var shared = scope.ServiceProvider.GetRequiredService<ICfConnection>();
        await using (var first = factory.CreateSession())
        {
            using (var second = factory.CreateSession())
            {
                Assert.NotSame(first, second);
                Assert.NotSame(shared, first);
                Assert.Equal(7, second.QuerySingle<int>(Sql.Text("SELECT 7")));
            }
            Assert.Equal(1, connections[2].DisposeCount);
            Assert.Equal(0, connections[1].DisposeCount);
            Assert.Equal(8, await first.QuerySingleAsync<int>(Sql.Text("SELECT 8")));
        }
        Assert.Equal(1, connections[1].DisposeCount);
        Assert.Equal(0, connections[0].DisposeCount);
    }

    [Fact]
    public void AddConnectionFactory_SessaoSubstituta_ResolveImplementacaoExternaSemCriarConexaoPadrao()
    {
        var services = new ServiceCollection();
        services.AddScoped<ICfConnection>(_ => DelegatingSessionProxy.Wrap(new CfConnection(new CountingSqliteConnection())));
        services.AddConnectionFactory(_ => throw new InvalidOperationException("Default factory called"));
        using var provider = Build(services);
        using var scope = provider.CreateScope();
        var session = scope.ServiceProvider.GetRequiredService<ICfConnection>();
        Assert.IsAssignableFrom<DelegatingSessionProxy>(session);
        Assert.Equal(17, session.QuerySingle<int>(Sql.Text("SELECT 17")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AddConnectionFactory_OpcoesPorEscopo_AplicaDialetoMapeamentoEstritoELogger(bool customLogger)
    {
        var hostLogger = new RecordingSessionLogger();
        var sessionLogger = new RecordingSessionLogger();
        var services = new ServiceCollection();
        services.AddSingleton<ILogger<CfConnection>>(hostLogger);
        services.AddScoped<ISqlDialect>(_ => new ParameterOnlyDialect());
        string? commandText = null;
        services.AddConnectionFactory(_ => new CountingSqliteConnection(), _ => new SessionOptions
        {
            StrictMapping = true,
            Logger = customLogger ? sessionLogger : null,
            ConfigureCommand = command => commandText = command.CommandText
        });
        using var provider = Build(services);
        using var scope = provider.CreateScope();
        var session = scope.ServiceProvider.GetRequiredService<ICfConnection>();
        Assert.Equal(23, session.QuerySingle<int>(Sql.Interpolated($"SELECT {23}")));
        Assert.Equal("SELECT :p0", commandText);
        Assert.Throws<CfException>(() => session.Query<PedidoNumerado>(Sql.Text("SELECT 1 AS Id")));
        Assert.Contains("Executing QuerySingle", (customLogger ? sessionLogger : hostLogger).Messages);
        Assert.Empty((customLogger ? hostLogger : sessionLogger).Messages);
    }

    [Fact]
    public async Task BeginTransactionAsync_SessaoInjetada_CompartilhaTransacaoERespeitaCancelamento()
    {
        var services = new ServiceCollection();
        services.AddConnectionFactory(_ => new SqliteConnection("Data Source=:memory:"));
        await using var provider = Build(services);
        await using var scope = provider.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<ICfConnection>();
        await session.ExecuteAsync(Sql.Text("CREATE TABLE pedidos (id INTEGER)"));
        await using (var transaction = await session.BeginTransactionAsync())
        {
            await session.ExecuteManyAsync("INSERT INTO pedidos VALUES (@Id)", new[] { new { Id = 1 }, new { Id = 2 } });
            var ids = new List<int>();
            await foreach (var id in session.StreamAsync<int>(Sql.Text("SELECT id FROM pedidos ORDER BY id")))
                ids.Add(id);
            Assert.Equal(new[] { 1, 2 }, ids);
            await transaction.RollbackAsync();
        }
        Assert.Equal(0, await session.QuerySingleAsync<int>(Sql.Text("SELECT COUNT(*) FROM pedidos")));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            session.QueryAsync<int>(Sql.Text("SELECT 1"), cancellationToken: new CancellationToken(true)));
    }
}
