using System.Data;
using Npgsql;

namespace ConnectionFactory.Tests;

[Trait("Provider", "PostgreSQL")]
public sealed class PostgreSqlTests
{
    private static readonly QueryOptions Strict = new() { StrictMapping = true };

    private static NpgsqlConnection CreateConnection() => new(Environment.GetEnvironmentVariable("CF_TEST_POSTGRESQL"));

    [PostgreSqlFact]
    public async Task QueryAsync_ListaInteiraVazia_RespeitaInENotInInclusiveParaNulos()
    {
        await using var session = new CfConnection(CreateConnection());
        var empty = Sql.List(Array.Empty<int>());
        var predicate = Sql.Interpolated($"v IN {empty}");
        var inverse = Sql.Interpolated($"v NOT IN {empty}");
        Assert.Empty(await session.QueryAsync<int?>(Sql.Interpolated($"SELECT v FROM (VALUES (1), (NULL)) t(v) WHERE {predicate}")));
        Assert.Equal(new int?[] { 1, null }, await session.QueryAsync<int?>(
            Sql.Interpolated($"SELECT v FROM (VALUES (1), (NULL)) t(v) WHERE {inverse} ORDER BY v NULLS LAST")));
    }

    [PostgreSqlFact]
    public async Task QueryAsync_ListasComTiposDiferentes_MantemTiposEOrdemDosParametros()
    {
        await using var session = new CfConnection(CreateConnection());
        var codigo = Guid.NewGuid();
        var empty = Sql.List(new List<Guid?>());
        var values = Sql.List(new[] { codigo, Guid.NewGuid() });
        var sql = Sql.Interpolated($"SELECT {codigo}::uuid WHERE {codigo} NOT IN {empty} AND {codigo} IN {values}");
        Assert.Equal(codigo, await session.QuerySingleAsync<Guid>(sql));
    }

    [PostgreSqlFact]
    public async Task QuerySingleAsync_InsercaoComRetorno_PreservaTiposENulabilidadeNosDoisModos()
    {
        await using var session = new CfConnection(CreateConnection());
        await session.ExecuteAsync("""
            CREATE TEMP TABLE pedido (id integer GENERATED ALWAYS AS IDENTITY, codigo uuid,
                total numeric(14,2), nome text NOT NULL, nota text, criado timestamptz)
            """);
        var pedido = new PedidoPostgres(1, Guid.NewGuid(), 1234567890.35m, "D'Ávila", null,
            new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));
        var id = await session.QuerySingleAsync<int>(Sql.Interpolated($"""
            INSERT INTO pedido(codigo, total, nome, nota, criado)
            VALUES ({pedido.Codigo}, {pedido.Total}, {pedido.Nome}, {pedido.Nota}, {pedido.Criado}) RETURNING id
            """));
        Assert.Equal(pedido.Id, id);
        var query = Sql.Text("SELECT id, codigo, total, nome, nota, criado FROM pedido WHERE id = @id", new { id });
        Assert.Equal(pedido, session.QuerySingle<PedidoPostgres>(query));
        var result = await session.QuerySingleAsync<PedidoPostgres>(query, Strict);
        Assert.Equal(pedido, result);
        Assert.Equal(TimeSpan.Zero, result.Criado.Offset);
        var error = await Assert.ThrowsAsync<CfException>(() => session.QueryAsync<PedidoPostgres>(
            Sql.Text("SELECT id FROM pedido WHERE false"), Strict));
        Assert.Contains("Codigo", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [PostgreSqlFact]
    public async Task BeginTransactionAsync_CommitRollbackEDescarte_ReutilizaAMesmaSessao()
    {
        await using var session = new CfConnection(CreateConnection());
        await session.ExecuteAsync("CREATE TEMP TABLE pedido (id integer NOT NULL)");
        await using (var tx = await session.BeginTransactionAsync())
        {
            Assert.Same(tx, session.Transaction);
            Assert.Throws<InvalidOperationException>(() => session.BeginTransaction());
            await session.ExecuteAsync("INSERT INTO pedido VALUES (1)");
            await tx.CommitAsync();
        }
        Assert.Null(session.Transaction);
        using (var tx = session.BeginTransaction())
        {
            session.Execute("INSERT INTO pedido VALUES (2)");
            tx.Rollback();
        }
        await using (await session.BeginTransactionAsync())
            await session.ExecuteAsync("INSERT INTO pedido VALUES (3)");
        Assert.Equal(new[] { 1 }, await session.QueryAsync<int>("SELECT id FROM pedido"));
    }

    [PostgreSqlFact]
    public async Task QueryMultipleAsync_EsquemasDiferentes_LeCadaResultadoComSeuMapa()
    {
        await using var session = new CfConnection(CreateConnection());
        await using var grids = await session.QueryMultipleAsync(Sql.Text("SELECT 2 AS id; SELECT 'ação'::text AS nome"), Strict);
        Assert.Equal(new[] { 2 }, await grids.ReadAsync<int>());
        Assert.Equal(new[] { "ação" }, grids.Read<string>());
        Assert.Equal(3, await session.QuerySingleAsync<int>("SELECT 3"));
    }

    [PostgreSqlFact]
    public async Task StreamAsync_InterrupcaoAntecipada_LiberaALeituraEPreservaConexaoEmprestada()
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using (var session = new CfConnection(connection, dialect: null, leaveOpen: true))
        {
            var values = new List<int>();
            await foreach (var value in session.StreamAsync<int>(Sql.Text("SELECT generate_series(1, 2000)")))
            {
                values.Add(value);
                if (values.Count == 2) break;
            }
            Assert.Equal(new[] { 1, 2 }, values);
            Assert.Equal(7, session.QuerySingle<int>("SELECT 7"));
        }
        Assert.Equal(ConnectionState.Open, connection.State);
    }

    [PostgreSqlFact]
    public async Task QuerySingleAsync_CancelamentoNoServidor_PermiteNovaConsultaNaMesmaConexao()
    {
        await using var session = new CfConnection(CreateConnection());
        await using var observer = new CfConnection(CreateConnection());
        int pid = await session.QuerySingleAsync<int>("SELECT pg_backend_pid()");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        var pending = session.QuerySingleAsync<int>(Sql.Text("SELECT 1 FROM pg_sleep(30)"), cancellationToken: cancel.Token);
        try
        {
            var waiting = Sql.Text("SELECT EXISTS (SELECT FROM pg_stat_activity WHERE pid = @pid AND wait_event = 'PgSleep')", new { pid });
            while (!await observer.QuerySingleAsync<bool>(waiting, cancellationToken: timeout.Token))
                await Task.Delay(20, timeout.Token);
        }
        finally
        {
            await cancel.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        }
        Assert.Equal(pid, await session.QuerySingleAsync<int>("SELECT pg_backend_pid()"));
    }
}
