using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;

namespace TramaSql.Tests;

public sealed class WritePolicyTests
{
    [Fact]
    public void BulkUpsert_ParametrosReutilizadosNoSQLite_PreservaNulosEValidaChave()
    {
        using var db = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        db.Execute(Sql.Text("CREATE TABLE produto (codigo INTEGER PRIMARY KEY, nome TEXT)"));
        var map = BulkMap.For<(int? Codigo, string? Nome)>().Table("produto")
            .Key(p => p.Codigo, "codigo").Column(p => p.Nome, "nome");
        db.BulkUpsert(map, new (int?, string?)[] { (1, null), (1, "maçã"), (2, null) });
        Assert.Equal("maçã", db.QuerySingle<string>(Sql.Text("SELECT nome FROM produto WHERE codigo=1")));
        Assert.Equal(1, db.QuerySingle<int>(Sql.Text("SELECT COUNT(*) FROM produto WHERE nome IS NULL")));
        Assert.Throws<ArgumentException>(() => db.BulkUpsert(map, new (int?, string?)[] { (1, "x"), (null, "y") }));
        Assert.Equal("maçã", db.QuerySingle<string>(Sql.Text("SELECT nome FROM produto WHERE codigo=1")));
    }

    [Fact]
    public void Upsert_DialetoExterno_UsaComandoEParametrosDoAdaptador()
    {
        using var db = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"), new WriteDialect());
        db.Execute(Sql.Text("CREATE TABLE p (id int PRIMARY KEY, preco int)"));
        var map = BulkMap.For<int>().Table("p").Key(_ => 1, "id").Column(i => i, "preco");
        db.BulkUpsert(map, new[] { 10, 20 }, new() { ValidateSchema = true });
        Assert.Equal(21, db.QuerySingle<int>(Sql.Text("SELECT preco FROM p")));
    }

    [Fact]
    public void BulkDelete_ChaveSemUnicidadeOuVersaoObsoleta_NaoRemoveLinhas()
    {
        using var db = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        db.Execute(Sql.Text("CREATE TABLE p (id int PRIMARY KEY, versao int); INSERT INTO p VALUES (1,2),(2,2)"));
        var invalid = BulkMap.For<int>().Table("p").Key(i => i, "versao");
        Assert.Throws<InvalidOperationException>(() => db.BulkDelete(invalid, new[] { 2 }));
        var map = BulkMap.For<int>().Table("p").Key(i => i, "id").Match(i => i, "versao");
        Assert.Throws<DBConcurrencyException>(() => db.BulkDelete(map, new[] { 2, 1 }, new() { RequireOneRow = true }));
        Assert.Equal(2, db.QuerySingle<int>(Sql.Text("SELECT COUNT(*) FROM p")));
    }

    [Fact]
    public async Task ExecuteBatch_EntradaAssincronaComFalha_ReverteBlocosAnteriores()
    {
        await using var db = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        db.Execute(Sql.Text("CREATE TABLE dados (id int)"));
        static async IAsyncEnumerable<Sql> Statements()
        {
            yield return Sql.Interpolated($"INSERT INTO dados VALUES ({123})");
            await Task.Yield();
            throw new FormatException();
        }
        await Assert.ThrowsAsync<FormatException>(() => db.ExecuteBatchAsync(Statements()));
        Assert.Equal(0, db.QuerySingle<int>(Sql.Text("SELECT COUNT(*) FROM dados")));
    }

    [SqlServerFact, Trait("Provider", "SqlServer")]
    public void BulkInsert_GatilhoENulos_PreservaIntegridade()
    {
        using var db = new TramaSqlConnection(new SqlConnection(Environment.GetEnvironmentVariable("TRAMASQL_TEST_SQLSERVER")))
        {
            Options = new() { BulkInsertProvider = new SqlServerBulkInsertProvider() }
        };
        string table = "ts" + Guid.NewGuid().ToString("N");
        db.Execute(Sql.Interpolated($"CREATE TABLE {Sql.Text(table)} (id int identity primary key, valor int, marca int default 0)"));
        try
        {
            db.Execute(Sql.Interpolated($"CREATE TRIGGER trg{Sql.Text(table)} ON {Sql.Text(table)} AFTER INSERT AS UPDATE t SET marca=1 FROM {Sql.Text(table)} t JOIN inserted i ON i.id=t.id"));
            var map = BulkMap.For<int>().Table(table).Column(x => x, "valor");
            db.BulkInsert(map, new[] { 10, 20 });
            Assert.Equal(2, db.QuerySingle<int>(Sql.Interpolated($"SELECT COUNT(*) FROM {Sql.Text(table)} WHERE marca=1 AND id>0")));
            Assert.Throws<InvalidOperationException>(() => db.Upsert(map.Key(i => 1, "marca"), 30));
        }
        finally { db.Execute(Sql.Interpolated($"DROP TABLE {Sql.Text(table)}")); }
    }

    [SqlServerFact, Trait("Provider", "SqlServer")]
    public void BulkInsert_ConfiguracaoPersonalizada_ExecutaRegrasPorItem()
    {
        int calls = 0;
        using var db = new TramaSqlConnection(new SqlConnection(Environment.GetEnvironmentVariable("TRAMASQL_TEST_SQLSERVER")))
        {
            Options = new()
            {
                BulkInsertProvider = new SqlServerBulkInsertProvider(),
                ConfigureCommand = _ => calls++,
                Converters = TypeConverters.Empty.With<int>(x => Convert.ToInt32(x), i => i + 10)
            }
        };
        db.Execute(Sql.Text("CREATE TABLE #v (valor int)"));
        var map = BulkMap.For<int>().Table("#v").Column(i => i, "valor");
        var result = db.BulkInsert(map, new[] { 1, 2 });
        Assert.Equal(WriteStrategy.Sequential, result.Strategy);
        Assert.Equal(3, calls);
        Assert.Equal(23, db.QuerySingle<int>(Sql.Text("SELECT SUM(valor) FROM #v")));
        Assert.Throws<NotSupportedException>(() => db.BulkInsert(map, new[] { 3 }, new() { Strategy = WriteStrategy.BulkCopy }));
    }
}
