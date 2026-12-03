using System.Data;
using Microsoft.Data.SqlClient;

namespace TramaSql.Tests;

[Trait("Provider", "SqlServer")]
public sealed class SqlServerTests
{
    private static TramaSqlConnection Open() =>
        new(new SqlConnection(Environment.GetEnvironmentVariable("TRAMASQL_TEST_SQLSERVER")), SqlServerDialect.Instance);

    [SqlServerFact]
    public void Query_ListaComTextoNuloVazioEUnicode_PreservaValorEInicializador()
    {
        using var session = Open();
        var sql = Sql.Text("""
            SELECT codigo, Nota FROM (VALUES (1, CAST(NULL AS nvarchar(16))), (2, N''), (3, N'açúcar'))
                AS p(codigo, Nota) ORDER BY codigo
            """);
        Assert.Equal(new[] { "pendente", "", "açúcar" }, session.Query<PedidoComNota>(sql).Select(p => p.Nota));
        Assert.Equal(new string?[] { null, "", "açúcar" }, session.Query<PedidoComNota>(sql,
            new QueryOptions { StrictMapping = true }).Select(p => p.Nota));
    }

    [SqlServerFact]
    public void Query_ListaComInteirosAnulaveis_RespeitaInicializadorENulabilidadeDoSetter()
    {
        using var session = Open();
        var sql = Sql.Text("""
            SELECT Volumes, Codigo
            FROM (VALUES (1, CAST(NULL AS int), CAST(10 AS bigint)), (2, 0, 11)) AS p(Id, Volumes, Codigo)
            ORDER BY Id
            """);
        var strict = new QueryOptions { StrictMapping = true };
        var compatible = session.Query<PedidoComVolumes>(sql);
        var validated = session.Query<PedidoComVolumes>(sql, strict);
        Assert.Equal(new int?[] { 7, 0 }, compatible.Select(p => p.Volumes));
        Assert.Equal(new int?[] { null, 0 }, validated.Select(p => p.Volumes));
        Assert.Equal(new long?[] { 10, 11 }, validated.Select(p => p.Codigo));

        var error = Assert.Throws<TramaSqlException>(() => session.Query<PedidoComVolumes>(
            Sql.Text("SELECT 1 AS Volumes, CAST(NULL AS bigint) AS Codigo"), strict));
        Assert.Contains("ordinal 1, member 'Codigo'", error.Message);
    }

    [SqlServerFact]
    public void Query_LeitoresAlternadosNoModoCompativel_PreservaInicializadorEConversao()
    {
        using var server = Open();
        using var sqlite = new TramaSqlConnection(new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"));
        var sql = Sql.Text("SELECT CAST(8 AS bigint) AS codigo, CAST(NULL AS varchar(8)) AS Nota");
        var pedido = server.QuerySingle<PedidoComNota>(sql);
        Assert.Equal(8L, pedido.Id);
        Assert.Equal("pendente", pedido.Nota);

        var erro = Assert.Throws<TramaSqlException>(() => sqlite.Query<PedidoComNota>(
            Sql.Text("SELECT 3 AS codigo, 'ok' AS Nota UNION ALL SELECT 'invalido', NULL")));
        Assert.Contains("ordinal 0, member 'Id', expected Int64", erro.Message);
        Assert.Equal(8L, server.QuerySingle<PedidoComNota>(sql).Id);
    }

    [SqlServerFact]
    public void Query_InteirosNativosNoModoEstrito_PreservaTiposELimites()
    {
        using var session = Open();
        var options = new QueryOptions { StrictMapping = true };
        var pedido = session.QuerySingle<PedidoNumerado>(Sql.Text("""
            SELECT CAST(255 AS tinyint) AS Via, CAST(-32768 AS smallint) AS Serie,
                   CAST(2147483647 AS int) AS Numero, CAST(9223372036854775807 AS bigint) AS Id
            """), options);
        Assert.Equal(byte.MaxValue, pedido.Via);
        Assert.Equal(short.MinValue, pedido.Serie);
        Assert.Equal(int.MaxValue, pedido.Numero);
        Assert.Equal(long.MaxValue, pedido.Id);

        var quantidade = session.QuerySingle<QuantidadeProjetada>(Sql.Text("SELECT CAST(42 AS bigint) AS Quantidade"), options);
        Assert.Equal(42L, quantidade.Quantidade);
    }

    [SqlServerFact]
    public void Query_MesmaProjecaoNoSqlServerESqlite_PreservaConversoesENulosPorLeitor()
    {
        using var sqlServer = Open();
        using var sqlite = new TramaSqlConnection(new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"));
        var options = new QueryOptions { StrictMapping = true, OperationName = "LerCodigo" };
        var sql = Sql.Text("SELECT CAST(7 AS bigint) AS codigo");
        Assert.Equal(7L, sqlServer.QuerySingle<RegistroComCodigo>(sql, options).Id);

        var erro = Assert.Throws<TramaSqlException>(() => sqlite.Query<RegistroComCodigo>(
            Sql.Text("SELECT 3 AS codigo UNION ALL SELECT 'invalido'"), options));
        Assert.Contains("ordinal 0, member 'Id', expected Int64", erro.Message);
        Assert.Equal("LerCodigo", erro.Data["TramaSql.Operation"]);
        Assert.Equal(new long[] { 3, 17 }, sqlite.Query<RegistroComCodigo>(
            Sql.Text("SELECT 3 AS codigo UNION ALL SELECT '17'"), options).Select(item => item.Id));

        Assert.Equal(7L, sqlServer.QuerySingle<RegistroComCodigo>(sql, options).Id);
        var nulo = Assert.Throws<TramaSqlException>(() => sqlServer.QuerySingle<RegistroComCodigo>(
            Sql.Text("SELECT CAST(NULL AS bigint) AS codigo"), options));
        Assert.Contains("ordinal 0, member 'Id', expected Int64", nulo.Message);
        Assert.IsType<InvalidCastException>(nulo.InnerException);
        Assert.Equal(19L, sqlServer.QuerySingle<RegistroComCodigo>(
            Sql.Text("SELECT CAST('19' AS varchar(2)) AS codigo"), options).Id);
        Assert.Equal(new long[] { 7, 19 }, sqlServer.Query<RegistroComCodigo>(Sql.Text("""
            SELECT codigo FROM (VALUES (1, CAST(CAST(7 AS bigint) AS sql_variant)),
                   (2, CAST('19' AS sql_variant))) AS p(ordem, codigo) ORDER BY ordem
            """), options).Select(item => item.Id));
    }

    [SqlServerFact]
    public void Query_TextoEstritoComTiposSqlDistintos_PreservaValoresENulos()
    {
        using var session = Open();
        var options = new QueryOptions { StrictMapping = true };
        var unicode = session.QuerySingle<ObservacaoPedido>(
            Sql.Text("SELECT CAST(N'ação 東京' AS nvarchar(max)) AS Descricao, CAST('' AS varchar(1)) AS Codigo"), options);
        Assert.Equal("ação 東京", unicode.Descricao);
        Assert.Equal("", unicode.Codigo);

        var xml = session.QuerySingle<ObservacaoPedido>(
            Sql.Text("SELECT CAST('<p>42</p>' AS xml) AS Descricao, CAST(N'x' AS nchar(3)) AS Codigo"), options);
        Assert.Equal("<p>42</p>", xml.Descricao);
        Assert.Equal("x  ", xml.Codigo);

        var variant = session.QuerySingle<ObservacaoPedido>(
            Sql.Text("SELECT CAST(NULL AS nvarchar(12)) AS Descricao, CAST(42 AS sql_variant) AS Codigo"), options);
        Assert.Null(variant.Descricao);
        Assert.Equal("42", variant.Codigo);
    }

    [SqlServerFact]
    public void Query_NulabilidadeDoSetterEstrito_ValidaValorEColunaAusente()
    {
        using var session = Open();
        var options = new QueryOptions { StrictMapping = true };
        var rows = session.Query<ObservacaoPedido>(
            Sql.Text("SELECT Descricao, Codigo FROM (VALUES (1, 'nota', 'a'), (2, NULL, 'b')) AS p(Id, Descricao, Codigo) ORDER BY Id"),
            options);
        Assert.Collection(rows,
            first => Assert.Equal("nota", first.Descricao),
            second =>
            {
                Assert.Null(second.Descricao);
                Assert.Equal("b", second.Codigo);
            });

        var invalid = Assert.Throws<TramaSqlException>(() => session.Query<ObservacaoPedido>(
            Sql.Text("SELECT 'nota' AS Descricao, CAST(NULL AS varchar(1)) AS Codigo"), options));
        Assert.Contains("ordinal 1, member 'Codigo', expected String", invalid.Message);

        var missing = Assert.Throws<TramaSqlException>(() => session.Query<ObservacaoPedido>(
            Sql.Text("SELECT 'nota' AS Descricao WHERE 1=0"), options));
        Assert.Contains("Missing column 'Codigo'", missing.Message);
    }

    [SqlServerFact]
    public async Task QuerySingleAsync_ListaVaziaDeDatas_RespeitaIntervaloDoDatetime()
    {
        await using var session = Open();
        var datas = Sql.List(Array.Empty<DateTime>());
        Assert.Equal(1, await session.QuerySingleAsync<int>(
            Sql.Interpolated($"SELECT 1 WHERE CAST('20000101' AS datetime) NOT IN {datas}")));
    }

    [SqlServerFact]
    public async Task BeginTransactionAsync_CommitERollback_ContinuaNaMesmaSessao()
    {
        await using var session = Open();
        await session.ExecuteAsync("CREATE TABLE #pedido (Id int NOT NULL)");
        await using (var tx = await session.BeginTransactionAsync())
        {
            await session.ExecuteAsync("INSERT INTO #pedido VALUES (1)");
            await tx.CommitAsync();
        }
        await using (var tx = await session.BeginTransactionAsync())
        {
            await session.ExecuteAsync("INSERT INTO #pedido VALUES (2)");
            await tx.RollbackAsync();
        }
        Assert.Equal(new[] { 1 }, await session.QueryAsync<int>("SELECT Id FROM #pedido"));
    }

    [SqlServerFact]
    public async Task ExecuteAsync_ParametroDeSaida_PreservaPrecisaoEEscala()
    {
        await using var session = Open();
        await session.ExecuteAsync("CREATE PROCEDURE #total @valor decimal(12,3) OUTPUT AS SET @valor = 19.875");
        var total = new TramaSqlParameter("valor", DbType.Decimal, 0, ParameterDirection.Output, false, 12, 3, null);
        await session.ExecuteAsync(Sql.Procedure("#total", new[] { total }));
        Assert.Equal(19.875m, Assert.IsType<decimal>(total.ParamValue));
    }

    [SqlServerFact]
    public async Task ReadAsync_CancelamentoDuranteProximoResultado_LiberaSessao()
    {
        await using var session = Open();
        // Force the first result onto the wire before SQL Server starts waiting.
        // Rows come from a constant tally, not catalog views: reading sys.all_objects deadlocks with DDL from parallel tests.
        var query = Sql.Text("WITH n AS (SELECT v.x FROM (VALUES (1),(1),(1),(1),(1),(1),(1),(1),(1),(1)) v(x)) "
            + "SELECT TOP (4000) 1 FROM n a CROSS JOIN n b CROSS JOIN n c CROSS JOIN n d; WAITFOR DELAY '00:00:08'; SELECT 2");
        await using var grids = await session.QueryMultipleAsync(query);
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(250));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => grids.ReadAsync<int>(cancel.Token));
        Assert.Equal(5, await session.QuerySingleAsync<int>("SELECT 5"));
    }

    [SqlServerFact]
    public async Task GetLastIdentitySql_InsercaoComTrigger_DevolveIdentidadeDoEscopo()
    {
        await using var session = Open();
        await session.ExecuteAsync("USE tempdb");
        // SQL Server does not support triggers on local temporary tables. Transactional DDL rolls these objects back.
        await using var transaction = await session.BeginTransactionAsync();
        string suffix = Guid.NewGuid().ToString("N");
        string pedido = "dbo.tramasql_pedido_" + suffix;
        string audit = "dbo.tramasql_audit_" + suffix;
        await session.ExecuteAsync($"CREATE TABLE {pedido}(Id int IDENTITY(1,1), Nome varchar(8)); CREATE TABLE {audit}(Id int IDENTITY(100,1), Nome varchar(8))");
        await session.ExecuteAsync($"CREATE TRIGGER dbo.tramasql_trigger_{suffix} ON {pedido} AFTER INSERT AS INSERT INTO {audit}(Nome) SELECT Nome FROM inserted");
        var id = await session.QuerySingleAsync<int>($"INSERT INTO {pedido}(Nome) VALUES ('abc')" + session.Dialect.GetLastIdentitySql());
        Assert.Equal(1, id);
        Assert.Equal(100, await session.QuerySingleAsync<int>($"SELECT Id FROM {audit}"));
        await transaction.RollbackAsync();
    }
}
