using Microsoft.Data.SqlClient;

namespace TramaSql.Tests;

[Trait("Provider", "SqlServer")]
public sealed class SqlServerSingleUpsertTests
{
    private static TramaSqlConnection Open() =>
        new(new SqlConnection(Environment.GetEnvironmentVariable("TRAMASQL_TEST_SQLSERVER")));

    private static readonly BulkMap<int> Map = BulkMap.For<int>().Table("#teste")
        .Key(x => x / 10, "id").Column(x => x, "valor");

    [SqlServerFact]
    public async Task Upsert_IndicePerdeUnicidadeComXactAbort_PreservaTransacaoExterna()
    {
        using var db = Open();
        db.Execute(Sql.Text("SET XACT_ABORT ON; CREATE TABLE #teste(id int NOT NULL, valor int); " +
            "CREATE UNIQUE CLUSTERED INDEX ix ON #teste(id)"));
        db.Upsert(Map, 10);
        using var tx = db.BeginTransaction();
        using var borrowed = TramaSqlConnection.FromTransaction(db.Connection, tx);
        await borrowed.UpsertAsync(Map, 11);
        borrowed.Execute(Sql.Text("DROP INDEX ix ON #teste; CREATE CLUSTERED INDEX ix ON #teste(id)"));
        Assert.Throws<InvalidOperationException>(() => borrowed.Upsert(Map, 12));
        Assert.Equal(1, borrowed.QuerySingle<int>(Sql.Text("SELECT CAST(XACT_STATE() AS int)")));
        tx.Commit();
        Assert.Equal(11, db.QuerySingle<int>(Sql.Text("SELECT valor FROM #teste")));
    }

    [SqlServerFact]
    public async Task Upsert_TabelaRecriadaComOutraChave_RejeitaMapeamentoAnterior()
    {
        using var db = Open();
        foreach (string definition in new[]
        {
            "(id int, valor int PRIMARY KEY)",
            "(id int, valor int, PRIMARY KEY(id,valor))",
            "(id int, valor int PRIMARY KEY NONCLUSTERED); CREATE CLUSTERED INDEX ix ON #teste(id)",
            "(id int, valor int); CREATE CLUSTERED INDEX ix ON #teste(id)"
        })
        {
            db.Execute(Sql.Text("CREATE TABLE #teste(id int PRIMARY KEY, valor int)"));
            Assert.Equal(1, db.Upsert(Map, 10).Affected);
            Assert.Equal(1, (await db.UpsertAsync(Map, 11)).Affected);
            db.Execute(Sql.Text("DROP TABLE #teste"));
            db.Execute(Sql.Text("CREATE TABLE #teste" + definition));
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.UpsertAsync(Map, 20));
            Assert.Equal(0, db.QuerySingle<int>(Sql.Text("SELECT COUNT(*) FROM #teste")));
            db.Execute(Sql.Text("DROP TABLE #teste"));
        }
    }

    [SqlServerFact]
    public async Task Upsert_ConexaoReabertaEValorNulo_ReassociaParametrosERevalidaIndice()
    {
        using var db = Open();
        var map = BulkMap.For<int>().Table("#teste").Key(x => 1, "id")
            .Column(x => x == 0 ? (int?)null : x, "valor");
        db.Execute(Sql.Text("CREATE TABLE #teste(id int PRIMARY KEY, valor int NULL)"));
        foreach (int value in new[] { 0, 7, 0 })
        {
            Assert.Equal(1, (await db.UpsertAsync(map, value)).Affected);
            Assert.Equal(value, db.QuerySingle<int>(Sql.Text("SELECT COALESCE(valor,0) FROM #teste")));
        }
        db.Connection.Close();
        db.Execute(Sql.Text("CREATE TABLE #teste(id int, valor int NULL)"));
        Assert.Throws<InvalidOperationException>(() => db.Upsert(map, 8));
        db.Execute(Sql.Text("CREATE UNIQUE INDEX ix ON #teste(id)"));
        Assert.Equal(1, db.Upsert(map, 9).Affected);
    }

    [SqlServerFact]
    public async Task Upsert_IndiceAlteradoEntreChamadas_RevalidaSemEscrever()
    {
        using var db = Open();
        db.Execute(Sql.Text("CREATE TABLE #teste(id int, valor int); CREATE UNIQUE INDEX ix ON #teste(id) INCLUDE(valor)"));
        Assert.Equal(1, db.Upsert(Map, 10).Affected);
        Assert.Equal(1, (await db.UpsertAsync(Map, 11)).Affected);
        foreach (string ddl in new[]
        {
            "ALTER INDEX ix ON #teste DISABLE",
            "DROP INDEX ix ON #teste; CREATE INDEX ix ON #teste(id)",
            "DROP INDEX ix ON #teste; CREATE UNIQUE INDEX ix ON #teste(id,valor)",
            "DROP INDEX ix ON #teste; CREATE UNIQUE INDEX ix ON #teste(valor) INCLUDE(id)",
            "DROP INDEX ix ON #teste; CREATE UNIQUE INDEX ix ON #teste(id) WHERE id>0",
            "DROP INDEX ix ON #teste"
        })
        {
            db.Execute(Sql.Text(ddl));
            Assert.Throws<InvalidOperationException>(() => db.Upsert(Map, 12));
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.UpsertAsync(Map, 20));
            Assert.Equal(11, db.QuerySingle<int>(Sql.Text("SELECT valor FROM #teste")));
        }
        db.Execute(Sql.Text("CREATE UNIQUE INDEX ix ON #teste(id)"));
        Assert.Equal(1, db.Upsert(Map, 12).Affected);
    }

    [SqlServerFact]
    public async Task Upsert_TransacaoExternaOuCancelamento_PreservaControleDoChamador()
    {
        using var db = Open();
        db.Execute(Sql.Text("CREATE TABLE #teste(id int PRIMARY KEY, valor int)"));
        using (var tx = db.BeginTransaction())
        {
            using var borrowed = TramaSqlConnection.FromTransaction(db.Connection, tx);
            var connection = (SqlConnection)db.Connection;
            connection.StatisticsEnabled = true;
            connection.ResetStatistics();
            var result = await borrowed.UpsertAsync(Map, 10);
            Assert.Equal(1L, connection.RetrieveStatistics()["ServerRoundtrips"]);
            Assert.Equal(WriteStrategy.Sequential, result.Strategy);
            tx.Rollback();
        }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            db.UpsertAsync(Map, 20, cancellationToken: new CancellationToken(true)));
        Assert.Equal(0, db.QuerySingle<int>(Sql.Text("SELECT COUNT(*) FROM #teste")));
        db.Execute(Sql.Text("SET IMPLICIT_TRANSACTIONS ON"));
        db.Upsert(Map, 30);
        Assert.Equal(0, db.QuerySingle<int>(Sql.Text("SELECT @@TRANCOUNT")));
        Assert.Equal(2, db.QuerySingle<int>(Sql.Text("SELECT @@OPTIONS & 2")));
        db.Execute(Sql.Text("SET IMPLICIT_TRANSACTIONS OFF"));
    }
}
