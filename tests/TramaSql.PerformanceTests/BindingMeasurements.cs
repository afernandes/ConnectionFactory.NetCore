using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;

namespace TramaSql.PerformanceTests;

internal static class BindingMeasurements
{
    internal static void Run(int count)
    {
        string? server = Environment.GetEnvironmentVariable("TRAMASQL_BENCH_SQLSERVER");
        using DbConnection db = server == null ? new SqliteConnection("Data Source=:memory:") : new SqlConnection(server);
        db.Open();
        using var session = new TramaSqlConnection(db, null, leaveOpen: true);
        object? input = count switch
        {
            0 => null,
            1 => new { P1 = 1 },
            8 => new { P1 = 1, P2 = 2, P3 = 3, P4 = 4,
                P5 = 5, P6 = 6, P7 = 7, P8 = 8 },
            32 => new
            {
                P1 = 1, P2 = 2, P3 = 3, P4 = 4,
                P5 = 5, P6 = 6, P7 = 7, P8 = 8,
                P9 = 9, P10 = 10, P11 = 11, P12 = 12,
                P13 = 13, P14 = 14, P15 = 15, P16 = 16,
                P17 = 17, P18 = 18, P19 = 19, P20 = 20,
                P21 = 21, P22 = 22, P23 = 23, P24 = 24,
                P25 = 25, P26 = 26, P27 = 27, P28 = 28,
                P29 = 29, P30 = 30, P31 = 31, P32 = 32
            },
            _ => throw new ArgumentOutOfRangeException(nameof(count))
        };
        var sql = Sql.Text(count == 0 ? "SELECT 0" :
            "SELECT " + string.Join(" + ", Enumerable.Range(1, count).Select(i => $"@P{i}")), input);
        int expected = count * (count + 1) / 2;
        void Measure(string phase, int iterations)
        {
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < iterations; i++)
                if (session.QuerySingle<int>(sql) != expected) throw new InvalidOperationException("Unexpected sum.");
            double us = Stopwatch.GetElapsedTime(start).TotalMicroseconds / iterations;
            long allocated = (GC.GetAllocatedBytesForCurrentThread() - bytes) / iterations;
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{phase},{count},{us:F2},{allocated}"));
        }

        Measure("first", 1);
        for (int i = 0; i < 256; i++) session.QuerySingle<int>(sql);
        Measure("warm", 2048);
    }
}
