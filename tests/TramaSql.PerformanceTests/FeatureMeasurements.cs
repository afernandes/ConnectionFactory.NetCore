using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;

namespace TramaSql.PerformanceTests;

internal static class FeatureMeasurements
{
    internal static async Task RunAsync()
    {
        string? server = Environment.GetEnvironmentVariable("TRAMASQL_BENCH_SQLSERVER");
        await using DbConnection db = server == null ? new SqliteConnection("Data Source=:memory:") : new SqlConnection(server);
        await db.OpenAsync();
        using var session = new TramaSqlConnection(db, null, leaveOpen: true);
        string table = server == null ? "pedido" : "#pedido";
        db.Execute($"CREATE TABLE {table} (Id bigint PRIMARY KEY)");
        string insert = $"INSERT INTO {table} (Id) VALUES (@Id)";
        var sqlServer = db as SqlConnection;
        if (sqlServer != null) sqlServer.StatisticsEnabled = true;
        Console.WriteLine("case,method,size,round,elapsed_us,bytes,server_roundtrips,first_row_us");
        foreach (var size in new[] { 1, 100, 1000 })
        {
            var rows = Enumerable.Range(1, size).Select(id => new { Id = id }).ToArray();
            string[] methods = db.CanCreateBatch ? ["CF", "Dapper", "DbBatch"] : ["CF", "Dapper"];
            for (int round = 0; round < 7; round++)
            {
                for (int i = 0; i < methods.Length; i++)
                {
                    string method = methods[(round + i) % methods.Length];
                    using var tx = db.BeginTransaction();
                    using var borrowed = TramaSqlConnection.FromTransaction(db, tx);
                    sqlServer?.ResetStatistics();
                    long bytes = GC.GetAllocatedBytesForCurrentThread();
                    long start = Stopwatch.GetTimestamp();
                    int affected = method switch
                    {
                        "CF" => borrowed.ExecuteMany(insert, rows),
                        "Dapper" => db.Execute(insert, rows, tx),
                        _ => ExecuteBatch(db, tx, insert, size)
                    };
                    double us = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                    long allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
                    long trips = sqlServer == null ? -1 : Convert.ToInt64(sqlServer.RetrieveStatistics()["ServerRoundtrips"]);
                    if ((affected >= 0 && affected != size) || db.ExecuteScalar<int>($"SELECT COUNT(*) FROM {table}", transaction: tx) != size)
                        throw new InvalidOperationException("Batch count mismatch.");
                    tx.Rollback();
                    Write("write", method, size, round, us, allocated, trips, 0);
                }
            }
        }

        db.Execute(insert, Enumerable.Range(1, 1000).Select(id => new { Id = id }));
        string sql = $"SELECT Id,Id AS A,Id AS B,Id AS C,Id AS D,Id AS E,Id AS F,Id AS G FROM {table} ORDER BY Id";
        var strict = new QueryOptions { StrictMapping = true };
        foreach (int take in new[] { 1, 1000 })
        {
            for (int round = 0; round < 7; round++)
            {
                for (int i = 0; i < 2; i++)
                {
                    bool cf = (round + i) % 2 == 0;
                    long allocated = GC.GetTotalAllocatedBytes(true);
                    var start = Stopwatch.GetTimestamp();
                    var stream = cf ? session.StreamAsync<PedidoDetalhado>(Sql.Text(sql), strict) : db.QueryUnbufferedAsync<PedidoDetalhado>(sql);
                    int count = 0;
                    double first = 0;
                    await foreach (var item in stream)
                    {
                        if (++count == 1) first = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                        if (item.Id != count || item.A + item.B + item.C + item.D + item.E + item.F + item.G != count * 7)
                            throw new InvalidOperationException("Unexpected projection.");
                        if (count == take) break;
                    }
                    double elapsed = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                    long bytes = GC.GetTotalAllocatedBytes(true) - allocated;
                    if (count != take) throw new InvalidOperationException("Unexpected stream length.");
                    Write("stream8", cf ? "CF" : "Dapper", take, round, elapsed, bytes, -1, first);
                }
            }
        }
    }

    private static int ExecuteBatch(DbConnection db, DbTransaction transaction, string sql, int size)
    {
        using var batch = db.CreateBatch();
        batch.Transaction = transaction;
        for (int i = 1; i <= size; i++)
        {
            var command = batch.CreateBatchCommand();
            command.CommandText = sql;
            var parameter = command.CreateParameter();
            parameter.ParameterName = "@Id";
            parameter.DbType = DbType.Int32;
            parameter.Value = i;
            command.Parameters.Add(parameter);
            batch.BatchCommands.Add(command);
        }
        return batch.ExecuteNonQuery();
    }

    private static void Write(string name, string method, int size, int round, double us, long bytes, long trips, double first) =>
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name},{method},{size},{round},{us:F2},{bytes},{trips},{first:F2}"));
}
