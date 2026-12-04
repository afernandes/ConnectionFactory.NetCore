using System.Data.Common;
using System.Reflection;
using System.Runtime.Loader;
using System.Runtime.Versioning;
using TramaSql;

/// <summary>Run both builds on the same open connection. Only the ORM and adapters are isolated.</summary>
internal static class BatchComparison
{
    internal static Action<DbConnection, DbTransaction, string> Load(string path, string engine, string table, int size, bool wide)
    {
        var context = new AssemblyLoadContext("PreviousTramaSql");
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var core = context.LoadFromAssemblyPath(Path.GetFullPath(path));
        if (core.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName != AppContext.TargetFrameworkName)
            throw new InvalidOperationException("The comparison DLL must target the benchmark framework.");
        foreach (var provider in new[] { "SqlServer", "PostgreSql" })
            context.LoadFromAssemblyPath(Path.Combine(directory, $"TramaSql.{provider}.dll"));
        var harness = context.LoadFromAssemblyPath(typeof(BatchComparison).Assembly.Location);
        var factory = harness.GetType(typeof(BatchComparison).FullName!)!.GetMethod(nameof(Create))!;
        return (Action<DbConnection, DbTransaction, string>)factory.Invoke(null, [engine, table, size, wide])!;
    }

    public static Action<DbConnection, DbTransaction, string> Create(string engine, string table, int size, bool wide)
    {
        var session = new SessionOptions
        {
            BulkInsertProvider = engine switch
            {
                "SqlServer" => new SqlServerBulkInsertProvider(),
                "PostgreSql" => new PostgreSqlBulkInsertProvider(),
                _ => null
            }
        };
        string text = new('x', 100);
        var rows = Enumerable.Range(1, size).Select(i => new Wide(i, i, i, i, i, i, i, text)).ToArray();
        var map = BulkMap.For<Wide>().Table(table).Key(x => x.id, "id").Column(x => x.valor, "valor");
        if (wide)
            map = map.Column(x => x.a, "a").Column(x => x.b, "b").Column(x => x.c, "c")
                .Column(x => x.d, "d").Column(x => x.e, "e").Column(x => x.nome, "nome");
        var ordered = new WriteOptions { BatchSize = 250 };
        var staged = new WriteOptions { Strategy = WriteStrategy.Staged, BatchSize = 4096 };
        return (connection, tx, mode) =>
        {
            using var db = TramaSqlConnection.FromTransaction(connection, tx, session);
            if (mode == "insert") db.BulkInsert(map, rows);
            else if (mode == "scalar") db.Upsert(map, rows[0]);
            else db.BulkUpsert(map, rows, mode == "staged" ? staged : ordered);
        };
    }
}
