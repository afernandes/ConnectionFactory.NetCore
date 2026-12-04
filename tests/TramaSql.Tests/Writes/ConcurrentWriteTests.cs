using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;

namespace TramaSql.Tests;

[Collection(PostgreSqlCollection.Name)]
public sealed class ConcurrentWriteTests(PostgreSqlFixture database)
{
    [Fact]
    public async Task Upsert_SQLiteConcorrente_MantemUmaLinhaPorChave()
    {
        string file = Path.GetTempFileName();
        try { await Verify(() => new SqliteConnection($"Data Source={file};Pooling=false")); }
        finally { File.Delete(file); }
    }

    [SqlServerFact, Trait("Provider", "SqlServer")]
    public Task Upsert_SqlServerConcorrente_MantemUmaLinhaPorChave() =>
        Verify(() => new SqlConnection(Environment.GetEnvironmentVariable("TRAMASQL_TEST_SQLSERVER")));

    [PostgreSqlFact, Trait("Provider", "PostgreSQL")]
    public Task Upsert_PostgreSqlConcorrente_MantemUmaLinhaPorChave() => Verify(database.CreateConnection);

    private static async Task Verify(Func<DbConnection> factory)
    {
        await using var setup = new TramaSqlConnection(factory());
        var table = "trama_" + Guid.NewGuid().ToString("N");
        var map = BulkMap.For<int>().Table(table).Key(i => i / 10, "id").Column(i => i, "valor");
        await setup.ExecuteAsync(Sql.Interpolated($"CREATE TABLE {Sql.Text(table)} (id int primary key, valor int)"));
        try
        {
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            int remaining = 4;
            var workers = Enumerable.Range(0, remaining).Select(worker => Task.Run(async () =>
            {
                await using var session = new TramaSqlConnection(factory());
                try { await session.OpenAsync(); }
                finally { if (Interlocked.Decrement(ref remaining) == 0) ready.SetResult(); }
                await ready.Task;
                for (int i = 1; i <= 12; i++)
                    await session.UpsertAsync(map, i * 10 + worker);
            })).ToArray();
            await Task.WhenAll(workers);
            Assert.Equal(12, setup.QuerySingle<int>(Sql.Interpolated($"SELECT COUNT(*) FROM {Sql.Text(table)}")));
            Assert.Equal(0, setup.QuerySingle<int>(Sql.Interpolated($"SELECT COUNT(*) FROM {Sql.Text(table)} WHERE valor < id*10 OR valor > id*10+3")));
        }
        finally { await setup.ExecuteAsync(Sql.Interpolated($"DROP TABLE {Sql.Text(table)}")); }
    }
}
