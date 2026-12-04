using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.Versioning;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Npgsql;
using TramaSql;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (typeof(TramaSqlConnection).Assembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName != AppContext.TargetFrameworkName)
    throw new InvalidOperationException("Build the benchmark and TramaSql for the same target framework.");
string engine = args[0];
int size = int.Parse(args[1]), rounds = int.Parse(args[2]);
bool wide = args[3] == "wide";
string? only = args.ElementAtOrDefault(4);
string? scenario = args.ElementAtOrDefault(5);
bool compareOne = only == "CompareOne";
if (compareOne)
{
    if (size != 1 || scenario is not ("new" or "existing")) throw new ArgumentException("CompareOne requires one UPSERT.");
    only = "Compare";
}
string? layout = args.ElementAtOrDefault(only == "Compare" ? 7 : 6);
bool tracked = layout == "tracked";
if (layout != null && (engine != "SqlServer" || layout is not ("tracked" or "permanent" or "secondary" or "nonclustered")))
    throw new ArgumentException("Unknown SQL Server table layout.");
bool fixed16 = args[3] == "fixed16";
if (fixed16 && (engine != "SqlServer" || size != 1 || only != "Scalar" || tracked))
    throw new ArgumentException("fixed16 requires SQL Server Scalar without Change Tracking.");
string[] additional = fixed16 ? Enumerable.Range(0, 14).Select(i => $"v{i}").ToArray() : [];
string definition = string.Concat(additional.Select(column => $", {column} int"));
string check = string.Concat(additional.Select((column, i) => $" AND {column}=id+{i + 1}"));
bool permanent = tracked || layout == "permanent";
if (permanent && (engine != "SqlServer" || size != 1 || wide || scenario is not ("new" or "existing")))
    throw new ArgumentException("Permanent tables require a small SQL Server single-row UPSERT.");
using DbConnection connection = engine switch
{
    "SQLite" => new SqliteConnection("Data Source=:memory:"),
    "SqlServer" => new SqlConnection(Environment.GetEnvironmentVariable(tracked ? "TRAMASQL_TEST_SQLSERVER_TRACKED" : "TRAMASQL_TEST_SQLSERVER")),
    "PostgreSql" => new NpgsqlConnection(Environment.GetEnvironmentVariable("TRAMASQL_TEST_POSTGRESQL")),
    _ => throw new ArgumentException("Unknown provider.")
};
connection.Open();
var server = connection as SqlConnection;
if (server != null) server.StatisticsEnabled = true;
using var fixture = permanent ? new BenchmarkTable(connection, tracked, definition) : null;
if (only == "VerifyTracked")
{
    if (!tracked || fixture == null) throw new ArgumentException("Specify tracked with VerifyTracked.");
    fixture.Verify();
    Console.WriteLine("Replaced primary key rejected without writing.");
    return;
}
string table = fixture?.Name ?? (server == null ? "medida" : "#medida");
string temp = engine == "PostgreSql" ? "TEMP " : "";
string extra = wide ? ", a int, b int, c int, d int, e int, nome varchar(120)" : definition;
using var command = connection.CreateCommand();
string pk = layout == "nonclustered" ? "PRIMARY KEY NONCLUSTERED" : "PRIMARY KEY";
command.CommandText = $"CREATE {temp}TABLE {table} (id int {pk}, valor int{extra})";
if (layout == "secondary") command.CommandText += $"; CREATE INDEX ix_valor ON {table}(valor)";
if (!permanent) command.ExecuteNonQuery();
var session = new SessionOptions
{
    BulkInsertProvider = server != null ? new SqlServerBulkInsertProvider() :
        engine == "PostgreSql" ? new PostgreSqlBulkInsertProvider() : null
};
var numbers = Enumerable.Range(1, size);
string[] fields = wide ? ["id", "valor", "a", "b", "c", "d", "e", "nome"] : ["id", "valor", .. additional];
string names = string.Join(",", fields);
string slots = string.Join(",", fields.Select(x => "@" + x));
string insert = $"INSERT INTO {table} ({names}) VALUES ({slots})";
string assignments = string.Join(",", fields.Skip(1).Select(x => x + "=" + (server == null ? "excluded." : "s.") + x));
string upsert = server == null ? insert + " ON CONFLICT(id) DO UPDATE SET " + assignments :
    $"MERGE INTO {table} WITH (HOLDLOCK) AS t USING (VALUES ({slots})) AS s ({names}) ON t.id=s.id " +
    $"WHEN MATCHED THEN UPDATE SET {assignments} WHEN NOT MATCHED THEN INSERT ({names}) VALUES ({string.Join(",", fields.Select(x => "s." + x))});";
Console.WriteLine("db,width,size,case,method,round,total_us,commit_us,allocated_bytes,roundtrips,process_peak_bytes");
if (only == "ScalarAsync")
{
    if (size != 1 || wide || permanent || scenario is not ("new" or "existing"))
        throw new ArgumentException("ScalarAsync requires one small row and a new or existing key.");
    var map = BulkMap.For<Small>().Table(table).Key(x => x.id, "id").Column(x => x.valor, "valor");
    var row = new Small(1, 1);
    string[] methods = ["TramaSingle", "DapperScalar", "TramaAuto", "DapperAuto"];
    for (int r = 0; r < rounds; r++)
    {
        foreach (var method in methods)
        {
            command.CommandText = $"DELETE FROM {table}";
            command.ExecuteNonQuery();
            if (scenario == "existing")
            {
                command.CommandText = $"INSERT INTO {table}(id,valor) VALUES(1,0)";
                command.ExecuteNonQuery();
            }
            using var tx = method.EndsWith("Auto", StringComparison.Ordinal) ? null : connection.BeginTransaction();
            using var db = tx == null ? new TramaSqlConnection(connection, null, leaveOpen: true) { Options = session }
                : TramaSqlConnection.FromTransaction(connection, tx, session);
            long start = Stopwatch.GetTimestamp();
            if (method.StartsWith("Trama", StringComparison.Ordinal)) await db.UpsertAsync(map, row);
            else await connection.ExecuteAsync(upsert, row, tx);
            long commit = Stopwatch.GetTimestamp();
            if (tx != null) await tx.CommitAsync();
            long end = Stopwatch.GetTimestamp();
            command.CommandText = $"SELECT COUNT(*) FROM {table} WHERE id=1 AND valor=1";
            if (Convert.ToInt32(command.ExecuteScalar()) != 1) throw new InvalidOperationException("Invalid write.");
            Console.WriteLine($"{engine},2,1,{scenario},{method},{r},{Stopwatch.GetElapsedTime(start,end).TotalMicroseconds:F2},{Stopwatch.GetElapsedTime(commit,end).TotalMicroseconds:F2},-1,-1,-1");
        }
        Array.Reverse(methods);
    }
    return;
}
if (fixed16)
    Run(new[] { new Fixed16(1) }, Fixed16.Map(table), null);
else if (wide)
{
    string text = new('x', 100);
    var map = BulkMap.For<Wide>().Table(table).Key(x => x.id, "id").Column(x => x.valor, "valor")
        .Column(x => x.a, "a").Column(x => x.b, "b").Column(x => x.c, "c")
        .Column(x => x.d, "d").Column(x => x.e, "e").Column(x => x.nome, "nome");
    Run(numbers.Select(i => new Wide(i, i, i, i, i, i, i, text)).ToArray(), map, GeneratedWrites.Execute);
}
else
{
    var map = BulkMap.For<Small>().Table(table).Key(x => x.id, "id").Column(x => x.valor, "valor");
    Run(numbers.Select(i => new Small(i, i)).ToArray(), map, GeneratedWrites.Execute);
}

void Run<T>(T[] rows, BulkMap<T> map, Func<DbConnection, string, T[], DbTransaction, int>? generated)
{
    var oldArm = only == "Compare" ? BatchComparison.Load(args[6], engine, table, size, wide) : null;
    var newArm = only == "Compare" ? BatchComparison.Create(engine, table, size, wide) : null;
    foreach (string test in new[] { "insert", "new", "existing", "mixed" })
    {
        if (scenario != null && scenario != "all" && test != scenario) continue;
        var methods = new List<string> { "Dapper", "DapperAOT", "Driver", "Batch", "Mapped" };
        if (server != null && only != "DapperAOT") methods[1] = "AOTSingle";
        if (session.BulkInsertProvider != null) methods.Add(test == "insert" ? "Copy" : "Staged");
        string checkedSql = "";
        if (test != "insert" && size == 1 && server != null)
        {
            // Keep the original, unguarded Dapper benchmark. Also compare equal guarantees.
            checkedSql = $"IF @@TRANCOUNT=0 SET IMPLICIT_TRANSACTIONS OFF; IF EXISTS (" +
                $"SELECT 1 FROM tempdb.sys.indexes WHERE object_id=OBJECT_ID('tempdb..#medida') AND is_unique=1 " +
                $"AND is_disabled=0 AND has_filter=0 AND is_hypothetical=0 AND INDEX_COL('tempdb..#medida',index_id,1)='id' " +
                $"AND INDEX_COL('tempdb..#medida',index_id,2) IS NULL) BEGIN {upsert} END ELSE RAISERROR('Missing key',16,1);";
            if (permanent) checkedSql = checkedSql.Replace("tempdb.sys.indexes", "sys.indexes")
                .Replace("tempdb..#medida", table);
            if (only == "Single" || only is "DapperChecked" or "TramaAuto" or "DapperAuto" or "CheckedAuto" or "TramaSingle")
                methods = ["TramaSingle", "Dapper", "DapperChecked", "TramaAuto", "DapperAuto", "CheckedAuto", "Mapped"];
        }
        if (only is "Hot" or "Scalar")
        {
            if (size != 1 || test == "insert")
                throw new ArgumentException("Hot and Scalar require a single-row UPSERT scenario.");
            methods = ["TramaSingle", only == "Scalar" ? "DapperScalar" : "Dapper", "TramaAuto", "DapperAuto"];
        }
        else if (only == "Compare")
            methods = size > 1 && test != "insert" && session.BulkInsertProvider != null
                ? ["BeforeOrdered", "AfterOrdered", "BeforeStaged", "AfterStaged"] : ["BeforeOrdered", "AfterOrdered"];
        else if (only == "Pair")
            methods = size > 1 && test != "insert" && session.BulkInsertProvider != null
                ? ["Mapped", "Dapper", "Staged"] : ["Mapped", "Dapper"];
        else if (only == "Sizes" && test == "insert" && session.BulkInsertProvider != null)
            methods = ["Mapped", "Block4096", "Block16384", "Copy"];
        else if (only != null && only != "Single") methods.RemoveAll(m => m != only);
        if (tracked && only is "Hot" or "Single")
        {
            methods.Remove("Mapped");
            methods.Add("DapperScalar");
        }
        string sql = test == "insert" ? insert : upsert;
        int seed = test == "existing" ? size : test == "mixed" ? size / 2 : 0;
        for (int round = 0; round < rounds; round++)
        {
            for (int j = 0; j < methods.Count; j++)
            {
                string method = only is "Compare" or "Hot" or "Scalar"
                    ? methods[round % 2 == 0 ? j : methods.Count - 1 - j] : methods[(j + round) % methods.Count];
                command.CommandText = $"DELETE FROM {table}";
                command.ExecuteNonQuery();
                if (seed > 0)
                {
                    string recursive = server == null ? "RECURSIVE " : "";
                    string max = server == null ? "" : " OPTION (MAXRECURSION 0)";
                    command.CommandText = $"WITH {recursive}seq(n) AS (SELECT 1 UNION ALL SELECT n+1 FROM seq WHERE n<{seed}) INSERT INTO {table} (id,valor) SELECT n,0 FROM seq{max}";
                    command.ExecuteNonQuery();
                }
                bool auto = method.EndsWith("Auto", StringComparison.Ordinal);
                using var tx = auto ? null : connection.BeginTransaction();
                using var db = auto ? new TramaSqlConnection(connection, null, leaveOpen: true) { Options = session }
                    : TramaSqlConnection.FromTransaction(connection, tx!, session);
                server?.ResetStatistics();
                long bytes = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                switch (method)
                {
                    case "Dapper": connection.Execute(sql, rows, tx); break;
                    case "DapperScalar": connection.Execute(sql, rows[0], tx); break;
                    case "DapperAuto": connection.Execute(sql, rows[0]); break;
                    case "DapperChecked":
                    case "CheckedAuto": connection.Execute(checkedSql, rows[0], tx); break;
                    case "TramaSingle":
                    case "TramaAuto": db.Upsert(map, rows[0]); break;
                    case "DapperAOT": generated!(connection, sql, rows, tx!); break;
                    case "AOTSingle":
                        if (rows is Wide[] w) GeneratedWrites.Single(connection, sql, w, tx!);
                        else GeneratedWrites.Single(connection, sql, (Small[])(object)rows, tx!);
                        break;
                    case "Copy": Copy(rows, tx!); break;
                    case "Batch": db.ExecuteBatch(sql, rows, new() { BatchSize = 250 }); break;
                    case "Mapped" when test == "insert": db.BulkInsert(map, rows, new() { BatchSize = 512 }); break;
                    case "Block4096": db.BulkInsert(map, rows, new() { BatchSize = 4096 }); break;
                    case "Block16384": db.BulkInsert(map, rows, new() { BatchSize = 16384 }); break;
                    case "Mapped": db.BulkUpsert(map, rows, new() { BatchSize = 250 }); break;
                    case "Staged": db.BulkUpsert(map, rows, new() { Strategy = WriteStrategy.Staged, BatchSize = 4096 }); break;
                    case "Driver": Direct(sql, tx!, rows); break;
                    case "BeforeOrdered": oldArm!(connection, tx!, compareOne ? "scalar" : test); break;
                    case "AfterOrdered": newArm!(connection, tx!, compareOne ? "scalar" : test); break;
                    case "BeforeStaged": oldArm!(connection, tx!, "staged"); break;
                    case "AfterStaged": newArm!(connection, tx!, "staged"); break;
                }
                long commit = Stopwatch.GetTimestamp();
                tx?.Commit();
                long end = Stopwatch.GetTimestamp();
                bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
                long trips = server == null ? -1 : Convert.ToInt64(server.RetrieveStatistics()["ServerRoundtrips"]);
                string all = wide ? " AND a=id AND b=id AND c=id AND d=id AND e=id AND nome='" + new string('x',100) + "'" : check;
                command.CommandText = $"SELECT COUNT(*) FROM {table} WHERE id BETWEEN 1 AND {size} AND valor=id{all}";
                if (Convert.ToInt32(command.ExecuteScalar()) != size) throw new InvalidOperationException("Invalid write.");
                using var process = only is "Compare" or "Hot" or "Scalar" ? null : Process.GetCurrentProcess();
                Console.WriteLine($"{(tracked ? "SqlServerTracked" : permanent ? "SqlServerPermanent" : engine)},{fields.Length},{size},{test},{method},{round},{Stopwatch.GetElapsedTime(start,end).TotalMicroseconds:F2},{Stopwatch.GetElapsedTime(commit,end).TotalMicroseconds:F2},{bytes},{trips},{process?.PeakWorkingSet64 ?? -1}");
            }
        }
    }
}

void Copy<T>(T[] rows, DbTransaction tx)
{
    if (server != null)
    {
        using var reader = rows is Wide[] w ? GeneratedWrites.Reader(w, fields) : GeneratedWrites.Reader((Small[])(object)rows, fields);
        using var copy = new SqlBulkCopy(server, SqlBulkCopyOptions.CheckConstraints | SqlBulkCopyOptions.FireTriggers |
            SqlBulkCopyOptions.KeepIdentity | SqlBulkCopyOptions.KeepNulls, (SqlTransaction)tx)
            { DestinationTableName = table, EnableStreaming = true };
        foreach (var field in fields) copy.ColumnMappings.Add(field, field);
        copy.WriteToServer(reader);
    }
    else
    {
        using var importer = ((NpgsqlConnection)connection).BeginBinaryImport($"COPY {table} ({names}) FROM STDIN (FORMAT BINARY)");
        foreach (var row in rows)
        {
            importer.StartRow();
            if (row is Wide w)
            {
                importer.Write(w.id);
                importer.Write(w.valor);
                importer.Write(w.a);
                importer.Write(w.b);
                importer.Write(w.c);
                importer.Write(w.d);
                importer.Write(w.e);
                importer.Write(w.nome);
            }
            else if (row is Small s)
            {
                importer.Write(s.id);
                importer.Write(s.valor);
            }
        }
        importer.Complete();
    }
}

void Direct<T>(string sql, DbTransaction tx, T[] rows)
{
    using var batch = connection.CanCreateBatch ? connection.CreateBatch() : null;
    using var single = batch == null ? connection.CreateCommand() : null;
    if (batch != null) batch.Transaction = tx;
    if (single != null)
    {
        single.Transaction = tx;
        single.CommandText = sql;
    }
    foreach (var row in rows)
    {
        var item = batch?.CreateBatchCommand();
        if (item != null) item.CommandText = sql;
        var parameters = item?.Parameters ?? single!.Parameters;
        for (int i = 0; i < fields.Length; i++)
        {
            if (parameters.Count == i)
            {
                var parameter = item?.CreateParameter() ?? single!.CreateParameter();
                parameter.ParameterName = "@" + fields[i];
                parameters.Add(parameter);
            }
            parameters[i].Value = row switch
            {
                Small s => i == 0 ? s.id : s.valor,
                Wide w => i switch { 0 => w.id, 1 => w.valor, 2 => w.a, 3 => w.b, 4 => w.c, 5 => w.d, 6 => w.e, _ => w.nome },
                _ => throw new InvalidOperationException()
            };
        }
        if (item == null) single!.ExecuteNonQuery();
        else
        {
            batch!.BatchCommands.Add(item);
            if (batch.BatchCommands.Count == 250)
            {
                batch.ExecuteNonQuery();
                batch.BatchCommands.Clear();
            }
        }
    }
    if (batch?.BatchCommands.Count > 0) batch.ExecuteNonQuery();
}
