using System.Data;
using System.Globalization;
using Npgsql;

namespace TramaSql.Tests;

[Trait("Provider", "PostgreSQL")]
[Collection(PostgreSqlCollection.Name)]
public sealed class PostgreSqlTests(PostgreSqlFixture database)
{
    private static readonly QueryOptions Strict = new() { StrictMapping = true };

    private NpgsqlConnection CreateConnection() => database.CreateConnection();

    [PostgreSqlFact]
    public async Task ExecuteMany_PostgreSql_RespeitaCardinalidadeETransacaoExterna()
    {
        await using var connection = CreateConnection();
        await SessionFeatureTests.VerifyWrites(connection, "pedido", temporary: true);
    }

    [PostgreSqlFact]
    public Task QueryMultipleAsync_PostgreSqlESqlite_UsaDriverDaChave() =>
        KeyedSessionTests.VerifyTwoDrivers(CreateConnection, "SELECT pg_backend_pid()");

    [PostgreSqlFact]
    public async Task QueryAsync_ListaInteiraVazia_RespeitaInENotInInclusiveParaNulos()
    {
        await using var session = new TramaSqlConnection(CreateConnection());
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
        await using var session = new TramaSqlConnection(CreateConnection());
        var codigo = Guid.NewGuid();
        var empty = Sql.List(new List<Guid?>());
        var values = Sql.List(new[] { codigo, Guid.NewGuid() });
        var sql = Sql.Interpolated($"SELECT {codigo}::uuid WHERE {codigo} NOT IN {empty} AND {codigo} IN {values}");
        Assert.Equal(codigo, await session.QuerySingleAsync<Guid>(sql));
    }

    [PostgreSqlFact]
    public async Task QuerySingleAsync_InsercaoComRetorno_PreservaTiposENulabilidadeNosDoisModos()
    {
        await using var session = new TramaSqlConnection(CreateConnection());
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
        var error = await Assert.ThrowsAsync<TramaSqlException>(() => session.QueryAsync<PedidoPostgres>(
            Sql.Text("SELECT id FROM pedido WHERE false"), Strict));
        Assert.Contains("Codigo", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [PostgreSqlFact]
    public async Task BeginTransactionAsync_CommitRollbackEDescarte_ReutilizaAMesmaSessao()
    {
        await using var session = new TramaSqlConnection(CreateConnection());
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
        await using var session = new TramaSqlConnection(CreateConnection());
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
        await using (var session = new TramaSqlConnection(connection, dialect: null, leaveOpen: true))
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
        await using var session = new TramaSqlConnection(CreateConnection());
        await using var observer = new TramaSqlConnection(CreateConnection());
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

    [PostgreSqlFact]
    public async Task CreateTransaction_DescarteSemCommit_DesfazAlteracoesNoPostgreSql()
    {
        await using var session = new TramaSqlConnection(CreateConnection());
        await session.ExecuteAsync("CREATE TEMP TABLE pedido (id integer NOT NULL)");
        using (var tx = session.CreateTransaction())
        {
            session.Execute("INSERT INTO pedido VALUES (1)");
            tx.Commit();
        }
        using (session.CreateTransaction())
            session.Execute("INSERT INTO pedido VALUES (2)");

        Assert.Null(session.Transaction);
        Assert.Equal(new[] { 1 }, await session.QueryAsync<int>("SELECT id FROM pedido ORDER BY id"));
    }

    [PostgreSqlFact]
    public async Task ExecuteAsync_EnumComConversorParaInteiro_GravaValorSubjacenteEDbNullNoPostgreSql()
    {
        var conversores = TypeConverters.Empty.With(
            valor => (SituacaoPedido)Convert.ToInt32(valor, CultureInfo.InvariantCulture),
            situacao => (int)situacao);
        await using var session = new TramaSqlConnection(CreateConnection()) { Options = new SessionOptions { Converters = conversores } };
        await session.ExecuteAsync("""
            CREATE TEMP TABLE pedido (id bigint NOT NULL, situacao integer NOT NULL, situacao_anterior integer NULL)
            """);
        const string insert = "INSERT INTO pedido VALUES (@id, @situacao, @anterior)";
        await session.ExecuteAsync(Sql.Text(insert, new { id = 1L, situacao = SituacaoPedido.Cancelado, anterior = (SituacaoPedido?)null }));
        await session.ExecuteAsync(Sql.Text(insert, new { id = 2L, situacao = SituacaoPedido.Aberto, anterior = (SituacaoPedido?)SituacaoPedido.Faturado }));

        var pedidos = await session.QueryAsync<PedidoSituacao>(
            "SELECT id, situacao, situacao_anterior AS SituacaoAnterior FROM pedido ORDER BY id", Strict);

        Assert.Equal([SituacaoPedido.Cancelado, SituacaoPedido.Aberto], pedidos.Select(p => p.Situacao));
        Assert.Equal([null, SituacaoPedido.Faturado], pedidos.Select(p => p.SituacaoAnterior));
        Assert.Equal(new[] { 3, 1 }, await session.QueryAsync<int>("SELECT situacao FROM pedido ORDER BY id"));
    }

    [PostgreSqlFact]
    public async Task ExecuteAsync_EnumMapeadoNoNpgsql_PreservaTipoEnumNativoNoPostgreSql()
    {
        string tipo = "situacao_pedido_" + Guid.NewGuid().ToString("N");
        await using (var setup = new TramaSqlConnection(CreateConnection()))
            await setup.ExecuteAsync($"CREATE TYPE {tipo} AS ENUM ('aberto', 'faturado', 'cancelado')");
        try
        {
            var builder = new NpgsqlDataSourceBuilder(database.ConnectionString);
            builder.MapEnum<SituacaoPedido>(tipo);
            await using var dataSource = builder.Build();
            await using var session = new TramaSqlConnection(dataSource.CreateConnection());
            await session.ExecuteAsync($"CREATE TEMP TABLE pedido (id bigint NOT NULL, situacao {tipo} NOT NULL, situacao_anterior {tipo} NULL)");

            const string insert = "INSERT INTO pedido VALUES (@id, @situacao, @anterior)";
            await session.ExecuteAsync(Sql.Text(insert, new { id = 1L, situacao = SituacaoPedido.Faturado, anterior = (SituacaoPedido?)SituacaoPedido.Aberto }));
            await session.ExecuteAsync(Sql.Text(insert, new { id = 2L, situacao = SituacaoPedido.Cancelado, anterior = (SituacaoPedido?)null }));

            var pedidos = await session.QueryAsync<PedidoSituacao>(
                "SELECT id, situacao, situacao_anterior AS SituacaoAnterior FROM pedido ORDER BY id", Strict);
            var filtrado = await session.QuerySingleAsync<long>(Sql.Text("SELECT id FROM pedido WHERE situacao = @situacao",
                new { situacao = SituacaoPedido.Cancelado }));

            Assert.Equal([SituacaoPedido.Faturado, SituacaoPedido.Cancelado], pedidos.Select(p => p.Situacao));
            Assert.Equal([SituacaoPedido.Aberto, null], pedidos.Select(p => p.SituacaoAnterior));
            Assert.Equal(2L, filtrado);
            Assert.Equal(new[] { "faturado", "cancelado" }, await session.QueryAsync<string>("SELECT situacao::text FROM pedido ORDER BY id"));
        }
        finally
        {
            await using var cleanup = new TramaSqlConnection(CreateConnection());
            await cleanup.ExecuteAsync($"DROP TYPE IF EXISTS {tipo} CASCADE");
        }
    }

    [PostgreSqlFact]
    public async Task QueryAsync_RecordComMembrosAnulaveis_PreservaNulosETiposNativosNoPostgreSql()
    {
        await using var session = new TramaSqlConnection(CreateConnection());
        var sql = Sql.Text("""
            SELECT 1::bigint AS id, NULL::integer AS volumes, NULL::numeric(14,2) AS frete,
                   NULL::timestamptz AS previstaem, NULL::text AS observacao
            UNION ALL
            SELECT 2, 3, 15.90, '2026-12-10T12:00:00Z'::timestamptz, 'portaria'
            ORDER BY id
            """);

        var compativeis = await session.QueryAsync<EntregaAgendada>(sql);
        var estritas = await session.QueryAsync<EntregaAgendada>(sql, Strict);

        var esperadas = new[]
        {
            new EntregaAgendada(1, null, null, null, null),
            new EntregaAgendada(2, 3, 15.90m, new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero), "portaria")
        };
        Assert.Equal(esperadas, compativeis);
        Assert.Equal(esperadas, estritas);
    }

    [PostgreSqlFact]
    public async Task QueryAsync_DinheiroComConversorEmNumeric_PreservaCentavosNoPostgreSql()
    {
        var conversores = TypeConverters.Empty.With(valor => Dinheiro.De((decimal)valor), dinheiro => dinheiro.Valor);
        await using var session = new TramaSqlConnection(CreateConnection()) { Options = new SessionOptions { Converters = conversores } };
        await session.ExecuteAsync("CREATE TEMP TABLE lancamento (id integer NOT NULL, valor numeric(14,2) NULL)");
        var valores = new Dinheiro?[] { Dinheiro.De(1234567.895m), Dinheiro.De(0.01m), null };

        for (int i = 0; i < valores.Length; i++)
            await session.ExecuteAsync(Sql.Text("INSERT INTO lancamento VALUES (@id, @valor)", new { id = i + 1, valor = valores[i] }));

        Assert.Equal(valores, await session.QueryAsync<Dinheiro?>("SELECT valor FROM lancamento ORDER BY id"));
        Assert.Equal(1234567.91m, await session.QuerySingleAsync<decimal>("SELECT sum(valor) FROM lancamento"));
    }
}
