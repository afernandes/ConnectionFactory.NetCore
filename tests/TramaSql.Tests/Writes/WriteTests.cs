using System.Data;
using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;

namespace TramaSql.Tests;

[Collection(PostgreSqlCollection.Name)]
public sealed class WriteTests(PostgreSqlFixture database)
{
    [Fact]
    public Task Write_SQLite_RespeitaContrato() => Verify(new SqliteConnection("Data Source=:memory:"), null, "produtos");

    [SqlServerFact]
    public Task Write_SqlServer_RespeitaContrato() => Verify(
        new SqlConnection(Environment.GetEnvironmentVariable("TRAMASQL_TEST_SQLSERVER")), new SqlServerBulkInsertProvider(), "#produtos");

    [PostgreSqlFact, Trait("Provider", "PostgreSQL")]
    public Task Write_PostgreSql_RespeitaContrato() => Verify(database.CreateConnection(), new PostgreSqlBulkInsertProvider(), "produtos");

    private static async Task Verify(DbConnection connection, IBulkInsertProvider? adapter, string table)
    {
        await using var db = new TramaSqlConnection(connection) { Options = new() { BulkInsertProvider = adapter } };
        var map = BulkMap.For<int>().Table(table).Key(i => i / 10, "id").Key(i => 1, "loja")
            .Column(i => i, "preco").InsertOnly(i => i, "original").Column(i => i == 10 ? null : "maçã", "nome");
        var options = new WriteOptions { BatchSize = 2, ValidateSchema = true };
        Assert.Equal(0, db.BulkInsert(map, Array.Empty<int>()).Batches);
        Assert.Equal(ConnectionState.Closed, connection.State);
        string temp = connection is Npgsql.NpgsqlConnection ? "TEMP " : "";
        db.Execute(Sql.Interpolated($"CREATE {Sql.Text(temp + "TABLE")} {Sql.Text(table)} (id int, loja int, preco int CHECK (preco > 0), original int, nome varchar(40) DEFAULT 'default', PRIMARY KEY (id,loja))"));
        int Count() => db.QuerySingle<int>(Sql.Interpolated($"SELECT COUNT(*) FROM {Sql.Text(table)}"));
        var inserted = await db.BulkInsertAsync(map, Rows(), options);
        Assert.Equal(3, inserted.Submitted);
        Assert.Equal(3, inserted.Affected);
        Assert.Equal(adapter == null ? WriteStrategy.Sequential : WriteStrategy.BulkCopy, inserted.Strategy);
        Assert.Equal(1, db.QuerySingle<int>(Sql.Interpolated($"SELECT COUNT(*) FROM {Sql.Text(table)} WHERE nome IS NULL")));
        Assert.Equal(2, db.QuerySingle<int>(Sql.Interpolated($"SELECT COUNT(*) FROM {Sql.Text(table)} WHERE nome = {"maçã"}")));
        var result = await db.BulkUpsertAsync(map, new[] { 11, 40, 41, 42 }, options);
        Assert.Equal(4, Count());
        Assert.Equal(adapter == null ? WriteStrategy.Sequential : WriteStrategy.DbBatch, result.Strategy);
        Assert.Equal(42, db.QuerySingle<int>(Sql.Interpolated($"SELECT preco FROM {Sql.Text(table)} WHERE id=4")));
        Assert.Equal(40, db.QuerySingle<int>(Sql.Interpolated($"SELECT original FROM {Sql.Text(table)} WHERE id=4")));
        Assert.Equal(1, db.Upsert(map, 13).Submitted);
        var keys = db.BulkUpsert(map.Returning("id"), new[] { 43, 14, 50 });
        Assert.Equal(new[] { 4, 1, 5 }, keys.ReturnedKeys.Select(Convert.ToInt32));
        Assert.Equal(2, db.BulkUpdate(map, new[] { 44, 15 }).Affected);
        Assert.Equal(1, (await db.BulkDeleteAsync(map, new[] { 50 })).Affected);
        Assert.Equal(4, Count());
        var update = $"UPDATE {table} SET preco=@v WHERE id=@id";
        var commands = new[] { Sql.Text(update, new { id = 1, v = 18 }), Sql.Text(update, new { id = 2, v = 26 }) };
        Assert.Equal(2, db.ExecuteBatch(commands, new() { ParameterLimit = 2 }).Batches);
        Assert.Equal(18, db.QuerySingle<int>(Sql.Interpolated($"SELECT preco FROM {Sql.Text(table)} WHERE id=1")));
        Assert.Equal(26, db.QuerySingle<int>(Sql.Interpolated($"SELECT preco FROM {Sql.Text(table)} WHERE id=2")));
        await Assert.ThrowsAsync<DBConcurrencyException>(() => db.BulkUpdateAsync(map, new[] { 19, 99 }, new() { RequireOneRow = true }));
        Assert.Equal(18, db.QuerySingle<int>(Sql.Interpolated($"SELECT preco FROM {Sql.Text(table)} WHERE id=1")));
        await Assert.ThrowsAnyAsync<DbException>(() => db.BulkInsertAsync(map, new[] { 60, 70, 10 }, options));
        Assert.Equal(4, Count());
        Assert.ThrowsAny<DbException>(() => db.BulkInsert(map, new[] { -10 }));
        Assert.Equal(4, Count());
        await using (var tx = await db.BeginTransactionAsync())
        {
            await using var borrowed = TramaSqlConnection.FromTransaction(connection, tx, db.Options);
            borrowed.BulkInsert(map, new[] { 80 });
            Assert.Equal(5, Count());
            await tx.RollbackAsync();
        }
        Assert.Equal(4, Count());
        using var cancel = new CancellationTokenSource();
        IEnumerable<int> Cancelled()
        {
            yield return 60;
            cancel.Cancel();
            yield return 70;
        }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => db.BulkUpsertAsync(map, Cancelled(),
            new() { BatchSize = 1 }, cancel.Token));
        Assert.Equal(4, Count());

        if (adapter != null)
        {
            var staged = options with { Strategy = WriteStrategy.Staged };
            var changed = await db.BulkUpsertAsync(map, new[] { 17, 60, 70 }, staged);
            Assert.Equal(WriteStrategy.Staged, changed.Strategy);
            Assert.Equal(3, changed.Affected);
            Assert.Equal(6, Count());
            Assert.Equal(10, db.QuerySingle<int>(Sql.Interpolated($"SELECT original FROM {Sql.Text(table)} WHERE id=1")));
            Assert.Equal(2, db.BulkUpdate(map, new[] { 16, 71 }, staged).Affected);
            Assert.ThrowsAny<DbException>(() => db.BulkUpsert(map, new[] { 80, 90, 81 }, staged));
            Assert.Equal(6, Count());
            Assert.Equal(2, db.BulkDelete(map, new[] { 60, 70 }, staged).Affected);
            var large = BulkMap.For<int>().Table(table).Key(i => i, "id")
                .Key(i => 2, "loja").Column(i => i, "preco");
            var load = db.BulkInsert(large, Enumerable.Range(1, 17000));
            Assert.Equal(2, load.Batches);
            Assert.Equal(17004, Count());
        }

        static async IAsyncEnumerable<int> Rows()
        {
            yield return 10;
            await Task.Yield();
            yield return 20;
            yield return 30;
        }
    }

    [Fact]
    public void BulkMap_IdentificadoresEChavesInvalidas_RejeitaAntesDeEscrever()
    {
        using var db = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        var map = BulkMap.For<int>().Table("dados").Column(x => x, "preco");
        Assert.Throws<ArgumentException>(() => map.Table("t; DROP TABLE t"));
        Assert.Throws<ArgumentException>(() => map.Key(x => x, "PRECO"));
        Assert.Throws<ArgumentException>(() => db.BulkDelete(map, new[] { 1 }));
        Assert.Throws<NotSupportedException>(() => db.BulkInsert(map, new[] { 1 }, new() { Strategy = WriteStrategy.BulkCopy }));
        Assert.Equal(ConnectionState.Closed, db.State);
        db.Execute(Sql.Text("CREATE TABLE dados (id integer primary key, preco int)"));
        Assert.Throws<ArgumentException>(() => db.Upsert(map.Key(x => (string?)null, "id"), 1));
        Assert.Throws<InvalidOperationException>(() => db.BulkDelete(map.Key(x => "ausente", "ausente"), new[] { 1 }));
        var keys = db.BulkInsert(map.Returning("id"), new[] { 10, 20 });
        Assert.Equal(new long[] { 1, 2 }, keys.ReturnedKeys.Cast<long>());
    }
}
