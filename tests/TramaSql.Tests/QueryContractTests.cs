using System.Data;
using Microsoft.Data.Sqlite;

namespace TramaSql.Tests;

public sealed class QueryContractTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Dispose_FalhaNoDescarteDaSubclasse_FechaConexaoEmprestada(bool assincrono)
    {
        await using var db = new SqliteConnection("Data Source=:memory:");
        var session = new AsyncCleanupSession(db, false, throwOnSyncCleanup: true);
        await session.OpenAsync();
        if (assincrono)
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await session.DisposeAsync());
        else
            Assert.Throws<InvalidOperationException>(session.Dispose);
        Assert.Equal(ConnectionState.Closed, db.State);
        Assert.Throws<ObjectDisposedException>(() => session.Connection);
        session.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Dispose_SessaoDerivadaComConexaoEmprestada_LiberaRecursoUmaVez(bool aberta)
    {
        await using var db = new SqliteConnection("Data Source=:memory:");
        if (aberta) await db.OpenAsync();
        var session = new LegacyCleanupSession(db);
        await session.OpenAsync();
        await session.DisposeAsync();
        session.Dispose();
        await session.DisposeAsync();
        Assert.Equal(1, session.CleanupCount);
        Assert.Equal(ConnectionState.Open, session.StateDuringCleanup);
        Assert.Equal(aberta ? ConnectionState.Open : ConnectionState.Closed, db.State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DisposeAsync_HookAssincronoESincrono_LiberaConexaoMesmoEmFalha(bool falha)
    {
        await using var db = new SqliteConnection("Data Source=:memory:");
        var session = new AsyncCleanupSession(db, falha);
        await session.OpenAsync();
        if (falha)
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await session.DisposeAsync());
        else
            await session.DisposeAsync();
        await session.DisposeAsync();
        session.Dispose();
        Assert.Equal(["async", "sync"], session.CleanupOrder);
        Assert.Equal(ConnectionState.Closed, db.State);
    }

    [Fact]
    public async Task Dispose_DescarteSincronoSeguidoDeAssincrono_ExecutaLimpezaUmaVez()
    {
        await using var db = new SqliteConnection("Data Source=:memory:");
        var session = new AsyncCleanupSession(db, false);
        session.Open();
        session.Dispose();
        await session.DisposeAsync();
        Assert.Equal(["sync"], session.CleanupOrder);
        Assert.Equal(ConnectionState.Closed, db.State);
    }

    private static readonly QueryOptions Strict = new() { StrictMapping = true, OperationName = "BuscarPedido" };
    private static TramaSqlConnection Open() => new(new SqliteConnection("Data Source=:memory:"), SqliteDialect.Instance);

    [Fact]
    public async Task QuerySingle_RecordComAlias_MapeiaConstrutorPorNome()
    {
        await using var session = Open();
        var row = await session.QuerySingleAsync<PedidoResumo>(Sql.Text("SELECT '32.76' AS Total, 19 AS codigo"), Strict);
        Assert.Equal(new PedidoResumo(19, 32.76m), row);
    }

    [Theory]
    [InlineData("SELECT 1 AS codigo", "Total")]
    [InlineData("SELECT 1 AS codigo, NULL AS Total", "ordinal 1")]
    [InlineData("SELECT 1 AS codigo, 'inválido' AS Total", "Decimal")]
    [InlineData("SELECT 1 AS codigo, 2 AS Total, 3 AS Total", "Ambiguous")]
    public async Task Query_ProjecaoEstritaInvalida_IdentificaFalha(string sql, string diagnostic)
    {
        await using var session = Open();
        var error = await Assert.ThrowsAsync<TramaSqlException>(() => session.QueryAsync<PedidoResumo>(Sql.Text(sql), Strict));
        Assert.Contains(diagnostic, error.Message);
        Assert.Equal("BuscarPedido", error.Data["TramaSql.Operation"]);
    }

    [Fact]
    public async Task Query_Cardinalidades_DistingueAusenciaEDuplicidade()
    {
        await using var session = Open();
        var none = Sql.Text("SELECT 'Ana' AS Nome WHERE 1=0");
        var two = Sql.Text("SELECT 'Ana' AS Nome UNION ALL SELECT 'Bia'");
        Assert.Null(await session.QueryFirstOrDefaultAsync<Contato>(none));
        Assert.Null(session.QuerySingleOrDefault<Contato>(none));
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.QuerySingleAsync<Contato>(none));
        Assert.Equal("Ana", (await session.QueryFirstAsync<Contato>(two)).Nome);
        Assert.Throws<InvalidOperationException>(() => session.QuerySingle<Contato>(two));
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.QuerySingleOrDefaultAsync<Contato>(two));
    }

    [Fact]
    public async Task Query_FragmentosComLista_VinculaValoresSemColisao()
    {
        await using var session = Open();
        var left = Sql.Interpolated($"{3} IN {Sql.List(new[] { 1, 3 })}");
        var right = Sql.Interpolated($"{7} NOT IN {Sql.List(Array.Empty<int>())}");
        var nome = "O'Brien";
        var query = Sql.Interpolated($"SELECT {nome} WHERE {left} AND {right}");
        Assert.Equal(nome, await session.QuerySingleAsync<string>(query));
        Assert.Empty(session.Query<int>(Sql.Interpolated($"SELECT 1 WHERE 1 IN {Sql.List(Array.Empty<int>())}")));
    }

    [Fact]
    public async Task StreamAsync_InterrupcaoECancelamento_LiberaLeitor()
    {
        await using var session = Open();
        var query = Sql.Text("SELECT 3 UNION ALL SELECT 5");
        await foreach (int value in session.StreamAsync<int>(query))
        {
            Assert.Equal(3, value);
            break;
        }
        using var cancel = new CancellationTokenSource();
        await using (var iterator = session.StreamAsync<int>(query).GetAsyncEnumerator(cancel.Token))
        {
            Assert.True(await iterator.MoveNextAsync());
            cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await iterator.MoveNextAsync());
        }
        Assert.Equal(9, await session.QuerySingleAsync<int>("SELECT 9"));
    }

    [Fact]
    public async Task QueryMultiple_LeituraParcialECompleta_RespeitaOrdemEDescarte()
    {
        await using var session = Open();
        var query = Sql.Text("SELECT 1 UNION ALL SELECT 2; SELECT 'fim'");
        using (var partial = session.QueryMultiple(query))
            Assert.Equal(new[] { 1, 2 }, partial.Read<int>());
        await using var results = await session.QueryMultipleAsync(query);
        Assert.Equal(new[] { 1, 2 }, await results.ReadAsync<int>());
        Assert.Equal(new[] { "fim" }, results.Read<string>());
        Assert.Throws<ObjectDisposedException>(() => results.Read<int>());
    }

    [Fact]
    public async Task BeginTransactionAsync_RollbackOuDescarte_DesfazAlteracoes()
    {
        await using var session = Open();
        await session.ExecuteAsync("CREATE TABLE pedidos (id INTEGER NOT NULL)");
        await using (var tx = await session.BeginTransactionAsync())
        {
            await session.ExecuteAsync("INSERT INTO pedidos VALUES (1)");
            Assert.Throws<InvalidOperationException>(() => session.BeginTransaction());
            await tx.RollbackAsync();
        }
        using (session.CreateTransaction(IsolationLevel.Serializable))
            session.Execute("INSERT INTO pedidos VALUES (2)");
        Assert.Equal(0, await session.QuerySingleAsync<int>("SELECT COUNT(*) FROM pedidos"));
    }

    [Fact]
    public void LazyLoad_ParadaAntecipada_PreservaConexaoAberta()
    {
        using var session = Open();
        session.Open();
        using var command = session.CreateTramaSqlCommand();
        Assert.Equal(13, command.LazyLoadForObjects<int>(TramaSqlCommandType.Text, "SELECT 13 UNION ALL SELECT 8").First());
        Assert.Equal(ConnectionState.Open, session.State);
        Assert.Empty(command.QueryForList("SELECT 1 WHERE 1=0"));
    }

    [Fact]
    public async Task OpenAsync_ConexaoEmprestadaFechada_RestauraEstado()
    {
        await using var db = new SqliteConnection("Data Source=:memory:");
        await using (var session = new TramaSqlConnection(db, null, leaveOpen: true))
            Assert.Equal(4, await session.QuerySingleAsync<int>("SELECT 4"));
        Assert.Equal(ConnectionState.Closed, db.State);
        await db.OpenAsync();
        Assert.Equal(ConnectionState.Open, db.State);
    }

    [Fact]
    public async Task QueryAsync_OperacaoPreCancelada_PreservaCancelamento()
    {
        await using var session = Open();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            session.QueryAsync<int>("SELECT 42", new CancellationToken(true)));
        using var command = session.CreateTramaSqlCommand();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            command.QueryAsync<int>("SELECT 42", new CancellationToken(true)));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            command.ExecuteReaderAsync(TramaSqlCommandType.Text, "SELECT 42", new CancellationToken(true)));
        Assert.Equal(ConnectionState.Closed, session.State);
    }

    [Fact]
    public async Task Query_ProjecoesConcorrentes_RespeitaOrdemDosCampos()
    {
        await Parallel.ForEachAsync(Enumerable.Range(1, 64), async (i, token) =>
        {
            await using var session = Open();
            var query = i % 2 == 0 ? "SELECT @i AS codigo, 7 AS Total" : "SELECT 7 AS Total, @i AS codigo";
            var row = await session.QuerySingleAsync<PedidoResumo>(Sql.Text(query, new { i }), Strict, token);
            Assert.Equal(new PedidoResumo(i, 7), row);
        });
    }

    [Fact]
    public void ExecuteScalar_NuloOuOverflow_RespeitaTipoDeDestino()
    {
        using var session = Open();
        using var command = session.CreateTramaSqlCommand();
        Assert.Null(command.ExecuteScalar<int?>(TramaSqlCommandType.Text, "SELECT NULL"));
        Assert.Throws<OverflowException>(() => command.ExecuteScalar<int>(TramaSqlCommandType.Text, "SELECT 2147483648"));
    }
}
