using System.Data.Common;
using MySqlConnector;
using Oracle.ManagedDataAccess.Client;

namespace TramaSql.Tests;

public sealed class NativeWriteTests
{
    [WriteDatabaseFact("ORACLE")]
    public Task BulkInsert_Oracle_GravaEReverte() =>
        Verify(new OracleConnection(Environment.GetEnvironmentVariable("TRAMASQL_TEST_ORACLE")), new OracleBulkInsertProvider());

    [WriteDatabaseFact("MYSQL")]
    public Task BulkInsert_MySql_GravaEReverte() =>
        Verify(new MySqlConnection(Environment.GetEnvironmentVariable("TRAMASQL_TEST_MYSQL")), new MySqlBulkInsertProvider());

    [WriteDatabaseFact("MARIADB")]
    public Task BulkInsert_MariaDb_GravaEReverte() =>
        Verify(new MySqlConnection(Environment.GetEnvironmentVariable("TRAMASQL_TEST_MARIADB")), new MySqlBulkInsertProvider());

    private static async Task Verify(DbConnection connection, IBulkInsertProvider provider)
    {
        await using var db = new TramaSqlConnection(connection) { Options = new() { BulkInsertProvider = provider } };
        string table = "T" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        db.Execute(Sql.Interpolated($"CREATE TABLE {Sql.Text(table)} (ID int PRIMARY KEY, NOME varchar(40), VALOR decimal(10,2))"));
        try
        {
            var map = BulkMap.For<int>().Table(table).Key(x => x, "ID").Column(x => x == 1 ? null : "olá", "NOME")
                .Column(x => x + 0.25m, "VALOR");
            var options = new WriteOptions { Strategy = WriteStrategy.BulkCopy, BatchSize = 2 };
            Assert.Equal(3, (await db.BulkInsertAsync(map, new[] { 1, 2, 3 }, options)).Affected);
            Assert.Equal(1, db.QuerySingle<int>(Sql.Interpolated($"SELECT COUNT(*) FROM {Sql.Text(table)} WHERE NOME IS NULL")));
            Assert.Equal("olá", db.QuerySingle<string>(Sql.Interpolated($"SELECT NOME FROM {Sql.Text(table)} WHERE ID = 2")));
            Assert.Equal(3.25m, db.QuerySingle<decimal>(Sql.Interpolated($"SELECT VALOR FROM {Sql.Text(table)} WHERE ID = 3")));
            var error = Record.Exception(() => db.BulkInsert(map, new[] { 4, 5, 1 }, options));
            Assert.True(error is DbException or System.Data.DataException, error?.ToString());
            Assert.Equal(3, db.QuerySingle<int>(Sql.Interpolated($"SELECT COUNT(*) FROM {Sql.Text(table)}")));
            Assert.Equal(1, db.BulkDelete(map, new[] { 1 }).Affected);
            var changes = BulkMap.For<int>().Table(table).Key(x => x / 10, "ID").Column(x => x + 0.25m, "VALOR");
            await db.BulkUpsertAsync(changes, new[] { 21, 40, 41 });
            Assert.Equal(21.25m, db.QuerySingle<decimal>(Sql.Interpolated($"SELECT VALOR FROM {Sql.Text(table)} WHERE ID = 2")));
            Assert.Equal(41.25m, db.QuerySingle<decimal>(Sql.Interpolated($"SELECT VALOR FROM {Sql.Text(table)} WHERE ID = 4")));
            if (connection is MySqlConnection)
            {
                db.Execute(Sql.Interpolated($"CREATE UNIQUE INDEX idx ON {Sql.Text(table)} (VALOR)"));
                Assert.Throws<InvalidOperationException>(() => db.Upsert(changes, 51));
            }
        }
        finally { db.Execute(Sql.Interpolated($"DROP TABLE {Sql.Text(table)}")); }
    }
}
