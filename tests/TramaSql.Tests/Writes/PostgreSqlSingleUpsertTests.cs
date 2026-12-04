using Npgsql;

namespace TramaSql.Tests;

[Trait("Provider", "PostgreSQL")]
[Collection(PostgreSqlCollection.Name)]
public sealed class PostgreSqlSingleUpsertTests(PostgreSqlFixture database)
{
    private static readonly BulkMap<int> Map = BulkMap.For<int>().Table("produto")
        .Key(x => x / 10, "id").Column(x => x, "valor");

    [PostgreSqlFact]
    public async Task Upsert_IndiceRemovidoPorOutraConexao_RejeitaPlanoAquecido()
    {
        using var db = new TramaSqlConnection(database.CreateConnection());
        using var ddl = new TramaSqlConnection(database.CreateConnection());
        string table = "produto_" + Guid.NewGuid().ToString("N");
        string index = "ix_" + table;
        var map = Map.Table(table);
        ddl.Execute(Sql.Text($"CREATE TABLE {table}(id int, valor int)"));
        try
        {
            ddl.Execute(Sql.Text($"CREATE UNIQUE INDEX {index} ON {table}(id)"));
            for (int i = 0; i < 12; i++) db.Upsert(map, 10);
            ddl.Execute(Sql.Text($"DROP INDEX {index}; CREATE INDEX {index} ON {table}(id)"));
            var error = await Assert.ThrowsAsync<PostgresException>(() => db.UpsertAsync(map, 20));
            Assert.Equal("42P10", error.SqlState);
            Assert.Equal(10, db.QuerySingle<int>(Sql.Text($"SELECT valor FROM {table}")));
            ddl.Execute(Sql.Text($"DROP INDEX {index}; CREATE UNIQUE INDEX {index} ON {table}(id)"));
            Assert.Equal(1, (await db.UpsertAsync(map, 11)).Affected);
        }
        finally
        {
            ddl.Execute(Sql.Text($"DROP TABLE {table}"));
        }
    }

    [PostgreSqlFact]
    public void Upsert_ParametroSemConversao_NaoAbortaTransacaoDoChamador()
    {
        using var db = new TramaSqlConnection(database.CreateConnection());
        db.Execute(Sql.Text("CREATE TEMP TABLE produto(id int PRIMARY KEY, valor int)"));
        var invalid = BulkMap.For<object>().Table("produto").Key(_ => 1, "id").Column(x => x, "valor");
        using var tx = db.BeginTransaction();
        db.Upsert(Map, 10);
        Assert.Throws<InvalidCastException>(() => db.Upsert(invalid, new object()));
        tx.Commit();
        Assert.Equal(10, db.QuerySingle<int>(Sql.Text("SELECT valor FROM produto")));
    }

    [PostgreSqlFact]
    public async Task Upsert_IndiceIncompativelAposPreparo_PermiteCommitDaTransacaoExterna()
    {
        using var db = new TramaSqlConnection(database.CreateConnection());
        db.Execute(Sql.Text("CREATE TEMP TABLE produto(id int, valor int)"));
        using var tx = db.BeginTransaction();
        using var borrowed = TramaSqlConnection.FromTransaction(db.Connection, tx);
        foreach (string incompatible in new[]
        {
            "CREATE INDEX ix ON produto(id)",
            "CREATE UNIQUE INDEX ix ON produto(id,valor)",
            "CREATE UNIQUE INDEX ix ON produto(valor)",
            "CREATE UNIQUE INDEX ix ON produto(id) WHERE id>0"
        })
        {
            borrowed.Execute(Sql.Text("CREATE UNIQUE INDEX ix ON produto(id) INCLUDE(valor)"));
            Assert.Equal(1, borrowed.Upsert(Map, 10).Affected);
            Assert.Equal(1, (await borrowed.UpsertAsync(Map, 11)).Affected);
            borrowed.Execute(Sql.Text("DROP INDEX ix"));
            borrowed.Execute(Sql.Text(incompatible));
            var error = await Assert.ThrowsAsync<PostgresException>(() => borrowed.UpsertAsync(Map, 12));
            Assert.Equal("42P10", error.SqlState);
            Assert.Equal(11, borrowed.QuerySingle<int>(Sql.Text("SELECT valor FROM produto")));
            borrowed.Execute(Sql.Text("DROP INDEX ix"));
        }
        tx.Commit();
        Assert.Equal(11, db.QuerySingle<int>(Sql.Text("SELECT valor FROM produto")));
    }

    [PostgreSqlFact]
    public void Upsert_ErroNoPreparo_PreservaSavepointDoChamador()
    {
        using var db = new TramaSqlConnection(database.CreateConnection());
        db.Execute(Sql.Text("CREATE TEMP TABLE produto(id int PRIMARY KEY, valor int)"));
        using var tx = db.BeginTransaction();
        db.Upsert(Map, 10);
        tx.Save("anterior");
        db.Execute(Sql.Text("ALTER TABLE produto DROP COLUMN valor"));
        Assert.Throws<PostgresException>(() => db.Upsert(Map, 11));
        Assert.Equal(1, db.QuerySingle<int>(Sql.Text("SELECT id FROM produto")));
        tx.Rollback("anterior");
        Assert.Equal(10, db.QuerySingle<int>(Sql.Text("SELECT valor FROM produto")));
        tx.Rollback();
        Assert.Equal(0, db.QuerySingle<int>(Sql.Text("SELECT count(*)::int FROM produto")));
    }
}
