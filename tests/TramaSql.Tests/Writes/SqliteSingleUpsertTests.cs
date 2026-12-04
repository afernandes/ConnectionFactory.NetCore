using Microsoft.Data.Sqlite;

namespace TramaSql.Tests;

public sealed class SqliteSingleUpsertTests
{
    [Fact]
    public void Upsert_CommitRejeitadoPorChaveEstrangeira_ReverteELiberaConexao()
    {
        using var db = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:;Foreign Keys=True"));
        db.Execute(Sql.Text("CREATE TABLE pai(id int PRIMARY KEY); INSERT INTO pai VALUES(1)"));
        db.Execute(Sql.Text("CREATE TABLE filho(id int PRIMARY KEY, pai int REFERENCES pai(id) DEFERRABLE INITIALLY DEFERRED)"));
        var map = BulkMap.For<int>().Table("filho").Key(x => x, "id").Column(x => x, "pai");
        db.Upsert(map, 1);
        Assert.Throws<SqliteException>(() => db.Upsert(map, 2));
        Assert.Equal(1, db.QuerySingle<int>(Sql.Text("SELECT COUNT(*) FROM filho")));
        db.Execute(Sql.Text("INSERT INTO pai VALUES(2)"));
        Assert.Equal(1, db.Upsert(map, 2).Affected);
    }

    [Fact]
    public void Upsert_BeginExternoEmSql_PreservaTransacaoAposFalhar()
    {
        using var db = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        var map = BulkMap.For<int>().Table("teste").Key(x => x, "id").Column(x => x, "valor");
        db.Execute(Sql.Text("CREATE TABLE teste(id int PRIMARY KEY, valor int)"));
        db.Upsert(map, 1);
        db.Execute(Sql.Text("BEGIN; DELETE FROM teste"));
        Assert.Throws<SqliteException>(() => db.Upsert(map, 2));
        Assert.Equal(0, db.QuerySingle<int>(Sql.Text("SELECT COUNT(*) FROM teste")));
        db.Execute(Sql.Text("ROLLBACK"));
        Assert.Equal(1, db.QuerySingle<int>(Sql.Text("SELECT COUNT(*) FROM teste")));
        db.Connection.Close();
        db.Execute(Sql.Text("CREATE TABLE teste(id int, valor int)"));
        Assert.Throws<SqliteException>(() => db.Upsert(map, 3));
    }

    [Fact]
    public async Task Upsert_IndiceRecriadoComMesmoNome_RevalidaSemGravar()
    {
        using var db = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        db.Execute(Sql.Text("CREATE TABLE produto(id integer, nome text)"));
        var map = BulkMap.For<string>().Table("produto").Key(_ => 1, "id").Column(x => x, "nome");
        foreach (string invalid in new[]
        {
            "CREATE INDEX ix ON produto(id)",
            "CREATE UNIQUE INDEX ix ON produto(nome)",
            "CREATE UNIQUE INDEX ix ON produto(id,nome)",
            "CREATE UNIQUE INDEX ix ON produto(id) WHERE id>0"
        })
        {
            db.Execute(Sql.Text("CREATE UNIQUE INDEX ix ON produto(id)"));
            Assert.Equal(1, db.Upsert(map, "teste").Affected);
            Assert.Equal(1, (await db.UpsertAsync(map, "nome diferente")).Affected);
            db.Execute(Sql.Text("DROP INDEX ix"));
            db.Execute(Sql.Text(invalid));
            await Assert.ThrowsAsync<SqliteException>(() => db.UpsertAsync(map, "inválido"));
            Assert.Equal("nome diferente", db.QuerySingle<string>(Sql.Text("SELECT nome FROM produto")));
            db.Execute(Sql.Text("DROP INDEX ix"));
        }
    }

    [Fact]
    public void Upsert_TriggerFalhaDepoisDaEscrita_ReverteTransacaoPropria()
    {
        using var db = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        var map = BulkMap.For<int>().Table("teste").Key(x => x, "id").Column(x => x, "valor");
        db.Execute(Sql.Text("CREATE TABLE teste(id int PRIMARY KEY, valor int)"));
        db.Upsert(map, 1);
        db.Execute(Sql.Text("CREATE TRIGGER falha AFTER INSERT ON teste BEGIN SELECT RAISE(FAIL,'erro'); END"));
        Assert.Throws<SqliteException>(() => db.Upsert(map, 2));
        Assert.Equal(1, db.QuerySingle<int>(Sql.Text("SELECT COUNT(*) FROM teste")));
        db.Execute(Sql.Text("DROP TRIGGER falha"));
        using var tx = db.BeginTransaction();
        db.Upsert(map, 3);
        tx.Rollback();
        Assert.Equal(1, db.QuerySingle<int>(Sql.Text("SELECT COUNT(*) FROM teste")));
    }
}
