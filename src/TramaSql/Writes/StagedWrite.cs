using System.Data.Common;

namespace TramaSql;

/// <summary>One temporary projection per operation, with uniqueness enforced by the database's own key semantics.</summary>
internal sealed class StagedWrite<T>
{
    internal string Table { get; }
    private readonly string _create;
    private readonly string _apply;
    private readonly string _drop;

    internal StagedWrite(TramaSqlConnection session, BulkMap<T> map, BulkSql<T> plan, BulkOperation operation)
    {
        bool ms = session.Provider.IsSqlServer;
        string Q(string name) => ms ? $"[{name}]" : $"\"{name}\"";
        string id = Guid.NewGuid().ToString("N");
        Table = (ms ? "#ts" : "ts") + id;
        string stage = Q(Table);
        string target = (map.Schema == null ? "" : Q(map.Schema) + ".") + Q(map.TableName!);
        string fields = string.Join(", ", plan.Columns.Select(c => Q(c.Name)));
        string values = string.Join(", ", plan.Columns.Select(c => "s." + Q(c.Name)));
        string keys = string.Join(", ", plan.Columns.Where(c => c.Role == ColumnRole.Key).Select(c => Q(c.Name)));
        var mutable = plan.Columns.Where(c => c.Role == ColumnRole.Mutable);
        string sets = string.Join(", ", mutable.Select(c => $"{Q(c.Name)} = s.{Q(c.Name)}"));
        string predicate = string.Join(" AND ", plan.Columns.Where(c => c.Role is ColumnRole.Key or ColumnRole.Match)
            .Select(c => $"t.{Q(c.Name)} = s.{Q(c.Name)}"));
        _create = (ms
            ? $"SELECT TOP (0) {values} INTO {stage} FROM {target} s CROSS JOIN (SELECT 1 AS n) x"
            : $"CREATE TEMP TABLE {stage} ON COMMIT DROP AS SELECT {fields} FROM {target} WITH NO DATA") +
            $"; CREATE UNIQUE INDEX {Q("ix" + id)} ON {stage} ({keys})";
        _drop = $"DROP TABLE {stage}";
        _apply = operation switch
        {
            BulkOperation.Upsert when ms =>
                $"MERGE INTO {target} WITH (HOLDLOCK) AS t USING {stage} AS s ON {predicate} " +
                $"WHEN MATCHED THEN UPDATE SET {sets} WHEN NOT MATCHED THEN INSERT ({fields}) VALUES ({values});",
            BulkOperation.Upsert =>
                $"INSERT INTO {target} ({fields}) SELECT {fields} FROM {stage} " +
                $"ON CONFLICT ({keys}) DO UPDATE SET {string.Join(", ", mutable.Select(c => $"{Q(c.Name)} = excluded.{Q(c.Name)}"))}",
            BulkOperation.Update when ms => $"UPDATE t SET {sets} FROM {target} t JOIN {stage} s ON {predicate}",
            BulkOperation.Update => $"UPDATE {target} t SET {sets} FROM {stage} s WHERE {predicate}",
            BulkOperation.Delete when ms => $"DELETE t FROM {target} t JOIN {stage} s ON {predicate}",
            BulkOperation.Delete => $"DELETE FROM {target} t USING {stage} s WHERE {predicate}",
            _ => throw new NotSupportedException("Staging is for keyed operations.")
        };
    }

    internal ValueTask<int> Create(DbTransaction tx, int? timeout, bool asyncIO, CancellationToken token) =>
        Execute(_create, tx, timeout, asyncIO, token);

    internal async ValueTask<int> Apply(DbTransaction tx, int? timeout, bool asyncIO, CancellationToken token)
    {
        int affected = await Execute(_apply, tx, timeout, asyncIO, token).ConfigureAwait(false);
        await Execute(_drop, tx, timeout, asyncIO, token).ConfigureAwait(false);
        return affected;
    }

    private static async ValueTask<int> Execute(string sql, DbTransaction tx, int? timeout, bool asyncIO, CancellationToken token)
    {
        using var command = tx.Connection!.CreateCommand();
        command.Transaction = tx;
        command.CommandText = sql;
        if (timeout.HasValue) command.CommandTimeout = timeout.Value;
        return asyncIO ? await command.ExecuteNonQueryAsync(token).ConfigureAwait(false) : command.ExecuteNonQuery();
    }
}
