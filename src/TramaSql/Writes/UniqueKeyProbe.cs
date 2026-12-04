namespace TramaSql;

internal static class UniqueKeyProbe
{
    // INDEX_COL counts key columns, excluding INCLUDE columns. Composite keys use the full,
    // order-independent catalog query. No successful validation is cached on the client.
    internal static string SqlServerGuard<T>(BulkMap<T> map, string general, string missing)
    {
        var keys = map.Columns.Where(c => c.Role == ColumnRole.Key).ToArray();
        string Reject(string probe) =>
            $"IF NOT EXISTS ({probe}) BEGIN RAISERROR('{missing}',16,1); RETURN; END ";
        if (keys.Length != 1) return Reject(general);
        string table = map.TableName!;
        string catalog = table.StartsWith('#') ? "tempdb.sys." : "sys.";
        string path = table.StartsWith('#') ? "tempdb.." + table :
            (map.Schema == null ? "" : $"[{map.Schema}].") + $"[{table}]";
        // A seek on the clustered index ID avoids scanning other indexes in the common
        // case. Never infer uniqueness from the index ID. Verify all flags and key positions.
        string Probe(bool clustered)
        {
            string id = clustered ? "1" : "index_id";
            string selection = clustered ? "TOP (1) @trama_key=1" : "1";
            return $"SELECT {selection} FROM {catalog}indexes WHERE object_id=OBJECT_ID('{path}') AND " +
                (clustered ? "index_id=1" : "index_id>1") +
                $" AND is_unique=1 AND is_disabled=0 AND has_filter=0 AND is_hypothetical=0 " +
                $"AND INDEX_COL('{path}',{id},1)='{keys[0].Name}' AND INDEX_COL('{path}',{id},2) IS NULL";
        }
        return $"DECLARE @trama_key bit; {Probe(true)}; IF @trama_key IS NULL " + Reject(Probe(false));
    }

    // All substituted fragments are identifiers validated when building the immutable map.
    internal static string? Create<T>(TramaSqlConnection session, BulkMap<T> map, BulkOperation operation)
    {
        if (operation == BulkOperation.Insert) return null;
        var keys = map.Columns.Where(c => c.Role == ColumnRole.Key).Select(c => c.Name).ToArray();
        string names = string.Join(",", keys.Select(k => $"'{k}'"));
        string table = map.TableName!;
        string? schema = map.Schema;
        string Match(string column) =>
            $"HAVING COUNT(*)={keys.Length} AND SUM(CASE WHEN {column} IN ({names}) THEN 1 ELSE 0 END)={keys.Length}";
        if (session.Provider.IsSqlServer)
        {
            string catalog = table.StartsWith('#') ? "tempdb.sys." : "sys.";
            string path = table.StartsWith('#') ? "tempdb.." + table : (schema == null ? "" : $"[{schema}].") + $"[{table}]";
            return $"""
                SELECT 1 FROM {catalog}indexes i
                JOIN {catalog}index_columns ic ON ic.object_id=i.object_id AND ic.index_id=i.index_id
                JOIN {catalog}columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id
                WHERE i.object_id=OBJECT_ID('{path}') AND ic.key_ordinal>0 AND i.is_unique=1
                    AND i.is_disabled=0 AND i.has_filter=0 AND i.is_hypothetical=0
                GROUP BY i.index_id {Match("c.name")}
                """;
        }
        // ON CONFLICT itself requires a matching unique constraint.
        if (operation == BulkOperation.Upsert &&
            session.Connection.GetType().FullName is "Microsoft.Data.Sqlite.SqliteConnection" or "Npgsql.NpgsqlConnection")
            return null;
        switch (session.Connection.GetType().FullName)
        {
            case "Npgsql.NpgsqlConnection":
                string path = (schema == null ? "" : $"\"{schema}\".") + $"\"{table}\"";
                return $"""
                    SELECT 1 FROM pg_catalog.pg_index i
                    CROSS JOIN LATERAL unnest(i.indkey) WITH ORDINALITY k(num,ord)
                    JOIN pg_catalog.pg_attribute a ON a.attrelid=i.indrelid AND a.attnum=k.num
                    WHERE i.indrelid='{path}'::regclass AND i.indisunique AND i.indisvalid
                        AND i.indpred IS NULL AND i.indexprs IS NULL AND k.ord<=i.indnkeyatts
                    GROUP BY i.indexrelid {Match("a.attname")}
                    """;
            case "Microsoft.Data.Sqlite.SqliteConnection":
                string db = schema == null ? "" : $",'{schema}'";
                return $"""
                    SELECT 1 FROM pragma_table_info('{table}'{db}) WHERE pk>0 GROUP BY (pk>0) {Match("name COLLATE NOCASE")}
                    UNION ALL
                    SELECT 1 FROM pragma_index_list('{table}'{db}) i JOIN pragma_index_info(i.name{db}) c
                    WHERE i."unique"=1 AND i.partial=0 GROUP BY i.name {Match("c.name COLLATE NOCASE")}
                    """;
            case "MySqlConnector.MySqlConnection":
            case "MySql.Data.MySqlClient.MySqlConnection":
                string database = schema == null ? "DATABASE()" : $"'{schema}'";
                // ON DUPLICATE KEY can react to any unique index, even one unrelated to the requested key.
                string grouping = operation == BulkOperation.Upsert ? "table_name" : "index_name";
                return $"""
                    SELECT 1 FROM information_schema.statistics WHERE table_schema={database}
                        AND BINARY table_name=BINARY '{table}' AND non_unique=0 GROUP BY {grouping} {Match("column_name")}
                        AND COUNT(DISTINCT index_name)=1 AND COUNT(sub_part)=0
                    """;
            case "Oracle.ManagedDataAccess.Client.OracleConnection":
                string owner = schema == null ? "SYS_CONTEXT('USERENV','CURRENT_SCHEMA')" : $"'{schema}'";
                return $"""
                    SELECT 1 FROM all_constraints i JOIN all_cons_columns c ON c.owner=i.owner AND c.constraint_name=i.constraint_name
                    WHERE i.owner={owner} AND i.table_name='{table}' AND i.constraint_type IN ('P','U')
                        AND i.status='ENABLED' AND i.validated='VALIDATED' GROUP BY i.constraint_name {Match("c.column_name")}
                    """;
            default:
                throw new NotSupportedException("Cannot verify the mapped key for this provider. Use explicit SQL with ExecuteBatch.");
        }
    }
}
