using TramaSql;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace TramaSql.Tests;

public sealed class KeyedSessionTests
{
    private static SqliteConnection Memory() => new("Data Source=:memory:");

    [Fact]
    public async Task AddKeyedTramaSql_DoisBancosEPadrao_IsolaConfiguracaoETransacao()
    {
        var services = new ServiceCollection();
        services.AddTramaSql(_ => Memory());
        services.AddTramaSql(_ => throw new InvalidOperationException("Duplicate default"));
        services.AddKeyedTramaSql("vendas", _ => Memory());
        services.AddKeyedTramaSql("vendas", _ => throw new InvalidOperationException("Duplicate key"));
        services.AddKeyedTramaSql("arquivo", _ => Memory());
        services.AddKeyedScoped<ISqlDialect>("vendas", (_, _) => new ParameterOnlyDialect());
        string? sql = null;
        services.AddKeyedScoped<SessionOptions>("vendas", (_, _) =>
            new SessionOptions { StrictMapping = true, ConfigureCommand = cmd => sql = cmd.CommandText });
        await using var root = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        await using var scope = root.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var sales = provider.GetRequiredKeyedService<ITramaSqlConnection>("vendas");
        var archive = provider.GetRequiredKeyedService<ITramaSqlConnection>("arquivo");
        var standard = provider.GetRequiredService<ITramaSqlConnection>();
        Assert.Same(sales, provider.GetRequiredKeyedService<ITramaSqlConnection>("vendas"));
        Assert.Null(provider.GetKeyedService<ITramaSqlConnection>("desconhecido"));
        Assert.Equal(3, sales.QuerySingle<int>(Sql.Interpolated($"SELECT {3}")));
        Assert.Equal("SELECT :p0", sql);
        Assert.Throws<TramaSqlException>(() => sales.Query<PedidoNumerado>(Sql.Text("SELECT 1 AS Id")));
        Assert.Single(archive.Query<PedidoNumerado>(Sql.Text("SELECT 1 AS Id")));
        var insert = Sql.Text("CREATE TABLE pedidos (id INTEGER)");
        await sales.ExecuteAsync(insert);
        await using (var tx = await sales.BeginTransactionAsync())
        {
            await sales.ExecuteAsync(Sql.Text("INSERT INTO pedidos VALUES (7)"));
            await using var grids = await sales.QueryMultipleAsync(Sql.Text("SELECT id FROM pedidos; SELECT 42"));
            Assert.Equal(7, await grids.ReadSingleAsync<int>());
            Assert.Equal(42, await grids.ReadSingleAsync<int>());
            await tx.RollbackAsync();
        }
        Assert.Equal(0, sales.QuerySingle<int>(Sql.Text("SELECT COUNT(*) FROM pedidos")));
        var tables = Sql.Text("SELECT COUNT(*) FROM sqlite_schema WHERE name = 'pedidos'");
        Assert.Equal(0, archive.QuerySingle<int>(tables));
        Assert.Equal(0, standard.QuerySingle<int>(tables));
        await using var independent = provider.GetRequiredKeyedService<ITramaSqlConnectionFactory>("vendas").CreateSession();
        Assert.Equal(0, independent.QuerySingle<int>(tables));
        Assert.Throws<TramaSqlException>(() => independent.Query<PedidoNumerado>(Sql.Text("SELECT 1 AS Id")));
    }

    [Fact]
    public void AddKeyedTramaSql_FabricaSubstituta_AtendeSessaoInjetadaEIndependente()
    {
        var services = new ServiceCollection();
        services.AddKeyedScoped<ITramaSqlConnectionFactory>("externo", (_, _) => new SubstituteSessionFactory());
        services.AddKeyedTramaSql("externo", _ => throw new InvalidOperationException("Default factory"));
        using var root = services.BuildServiceProvider();
        using var scope = root.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredKeyedService<ITramaSqlConnectionFactory>("externo");
        var shared = scope.ServiceProvider.GetRequiredKeyedService<ITramaSqlConnection>("externo");
        using var owned = factory.CreateSession();
        Assert.NotSame(shared, owned);
        Assert.Equal(2, Assert.IsType<SubstituteSessionFactory>(factory).Created);
        Assert.Throws<NotSupportedException>(() => shared.QueryMultiple(Sql.Text("SELECT 1")));
        Assert.Equal(1, shared.QuerySingle<int>(Sql.Text("SELECT 1")));
    }

    [SqlServerFact, Trait("Provider", "SqlServer")]
    public Task QueryMultipleAsync_SqlServerESqlite_UsaDriverDaChave() =>
        VerifyTwoDrivers(() => new SqlConnection(Environment.GetEnvironmentVariable("TRAMASQL_TEST_SQLSERVER")), "SELECT @@SPID");

    internal static async Task VerifyTwoDrivers(Func<System.Data.Common.DbConnection> createServer, string serverQuery)
    {
        var services = new ServiceCollection();
        services.AddKeyedTramaSql("local", _ => Memory());
        services.AddKeyedTramaSql("server", _ => createServer());
        await using var root = services.BuildServiceProvider();
        await using var scope = root.CreateAsyncScope();
        var local = scope.ServiceProvider.GetRequiredKeyedService<ITramaSqlConnection>("local");
        var server = scope.ServiceProvider.GetRequiredKeyedService<ITramaSqlConnection>("server");
        Assert.False(string.IsNullOrEmpty(await local.QuerySingleAsync<string>(Sql.Text("SELECT sqlite_version()"))));
        await using var results = await server.QueryMultipleAsync(Sql.Text(serverQuery + "; SELECT 42"));
        Assert.True(await results.ReadSingleAsync<int>() > 0);
        Assert.Equal(42, await results.ReadSingleAsync<int>());
    }
}
