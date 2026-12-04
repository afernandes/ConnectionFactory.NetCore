namespace TramaSql;

internal sealed class BulkSql<T>
{
    internal string Statement { get; }
    internal string SchemaProbe { get; }
    internal WriteColumn<T>[] Columns { get; }
    internal string[] Names { get; }
    internal string? KeyProbe { get; }
    internal Type Driver { get; }
    internal BulkOperation Operation { get; }
    private volatile string? _guarded;
    internal const string MissingKey = "TramaSql: mapped keys require an active unfiltered unique index.";

    internal bool FixedParameters { get; private set; }

    private volatile string? _implicit;
    internal string GuardedUpsert(BulkMap<T> map, bool activeTransaction)
    {
        if (_guarded == null)
        {
            FixedParameters = Columns.All(c => PreparedUpsert.TypeOf(c.Type).HasValue);
            _guarded = UniqueKeyProbe.SqlServerGuard(map, KeyProbe!, MissingKey) + Statement;
        }
        if (activeTransaction) return _guarded;
        return _implicit ??= "IF @@TRANCOUNT=0 AND @@OPTIONS & 2=2 SET IMPLICIT_TRANSACTIONS OFF; " + _guarded;
    }

    internal BulkSql(TramaSqlConnection session, BulkMap<T> map, BulkOperation operation)
    {
        if (!Enum.IsDefined(operation)) throw new ArgumentOutOfRangeException(nameof(operation));
        if (map.TableName == null || map.Columns.Length == 0)
            throw new ArgumentException("Specify a destination and at least one column.", nameof(map));
        Driver = session.Connection.GetType();
        Operation = operation;
        var driver = Driver.FullName;
        bool sqlServer = session.Provider.IsSqlServer;
        bool conflict = driver is "Microsoft.Data.Sqlite.SqliteConnection" or "Npgsql.NpgsqlConnection";
        bool mysql = driver is "MySqlConnector.MySqlConnection" or "MySql.Data.MySqlClient.MySqlConnection";
        bool oracle = driver == "Oracle.ManagedDataAccess.Client.OracleConnection";
        string Quote(string name) => sqlServer ? $"[{name}]" :
            mysql || driver == "Microsoft.Data.Sqlite.SqliteConnection" ? $"`{name}`" : $"\"{name}\"";
        string table = (map.Schema == null ? "" : Quote(map.Schema) + ".") + Quote(map.TableName);
        Columns = operation switch
        {
            BulkOperation.Delete => map.Columns.Where(c => c.Role is ColumnRole.Key or ColumnRole.Match).ToArray(),
            BulkOperation.Update => map.Columns.Where(c => c.Role != ColumnRole.InsertOnly).ToArray(),
            _ => map.Columns
        };
        Names = Enumerable.Range(0, Columns.Length).Select(i => $"p{i}").ToArray();
        var keys = Columns.Where(c => c.Role == ColumnRole.Key).ToArray();
        var mutable = Columns.Where(c => c.Role == ColumnRole.Mutable).ToArray();
        if (operation != BulkOperation.Insert && keys.Length == 0)
            throw new ArgumentException("Declare the unique key with Key().", nameof(map));
        if (operation is BulkOperation.Update or BulkOperation.Upsert && mutable.Length == 0)
            throw new ArgumentException("Specify at least one mutable column.", nameof(map));
        if (operation is BulkOperation.Upsert or BulkOperation.Insert && Columns.Any(c => c.Role == ColumnRole.Match))
            throw new ArgumentException("Match is available for update and delete only.", nameof(map));
        if (session.Dialect is IMappedWriteDialect custom)
        {
            var projection = Columns.Select((c, i) =>
                new WriteField(c.Name, custom.CreateParameterName(Names[i]), c.Role)).ToArray();
            var statement = custom.BuildWrite(operation, map.TableName, map.Schema, projection, map.ReturnedColumn);
            ArgumentException.ThrowIfNullOrWhiteSpace(statement.Text);
            ArgumentException.ThrowIfNullOrWhiteSpace(statement.SchemaProbe);
            Statement = statement.Text;
            SchemaProbe = statement.SchemaProbe;
            KeyProbe = statement.KeyProbe;
            return;
        }
        if (map.ReturnedColumn != null && (!sqlServer && !conflict || operation is BulkOperation.Delete or BulkOperation.Update))
            throw new NotSupportedException("Returning requires insert or upsert on SQL Server, SQLite or PostgreSQL.");

        string C(WriteColumn<T> c) => Quote(c.Name);
        string P(WriteColumn<T> c) => session.Dialect.CreateParameterName(Names[Array.IndexOf(Columns, c)]);
        string Join(IEnumerable<WriteColumn<T>> cols, Func<WriteColumn<T>, string> project) =>
            string.Join(", ", cols.Select(project));
        string predicate = string.Join(" AND ", Columns.Where(c => c.Role is ColumnRole.Key or ColumnRole.Match)
            .Select(c => $"{C(c)} = {P(c)}"));
        string fields = Join(Columns, C);
        string values = Join(Columns, P);
        string returned = map.ReturnedColumn == null ? "" : Quote(map.ReturnedColumn);
        string output = returned != "" && sqlServer ? " OUTPUT INSERTED." + returned : "";
        string returning = returned != "" && conflict ? " RETURNING " + returned : "";
        string insert = $"INSERT INTO {table} ({fields}){output} VALUES ({values})";
        // Qualify names so SQLite cannot interpret an unknown double-quoted identifier as a string literal.
        string probeFields = Join(Columns, c => $"t.{C(c)}") + (returned == "" ? "" : ", t." + returned);
        SchemaProbe = $"SELECT {probeFields} FROM {table} t WHERE 1=0";
        Statement = operation switch
        {
            BulkOperation.Insert => insert + returning,
            BulkOperation.Delete => $"DELETE FROM {table} WHERE {predicate}",
            BulkOperation.Update => $"UPDATE {table} SET {Join(mutable, c => $"{C(c)} = {P(c)}")} WHERE {predicate}",
            BulkOperation.Upsert when conflict =>
                $"{insert} ON CONFLICT ({Join(keys, C)}) DO UPDATE SET {Join(mutable, c => $"{C(c)} = excluded.{C(c)}")}{returning}",
            BulkOperation.Upsert when mysql =>
                $"{insert} ON DUPLICATE KEY UPDATE {Join(mutable, c => $"{C(c)} = {P(c)}")}",
            BulkOperation.Upsert when oracle =>
                $"MERGE INTO {table} t USING (SELECT {Join(Columns, c => $"{P(c)} {C(c)}")} FROM DUAL) s " +
                $"ON ({string.Join(" AND ", keys.Select(c => $"t.{C(c)} = s.{C(c)}"))}) " +
                $"WHEN MATCHED THEN UPDATE SET {Join(mutable, c => $"t.{C(c)} = s.{C(c)}")} " +
                $"WHEN NOT MATCHED THEN INSERT ({fields}) VALUES ({Join(Columns, c => $"s.{C(c)}")})",
            BulkOperation.Upsert when sqlServer =>
                $"MERGE INTO {table} WITH (HOLDLOCK) AS t USING (VALUES ({values})) AS s ({fields}) " +
                $"ON {string.Join(" AND ", keys.Select(c => $"t.{C(c)} = s.{C(c)}"))} " +
                $"WHEN MATCHED THEN UPDATE SET {Join(mutable, c => $"{C(c)} = s.{C(c)}")} " +
                $"WHEN NOT MATCHED THEN INSERT ({fields}) VALUES ({Join(Columns, c => $"s.{C(c)}")}){output};",
            _ => throw new NotSupportedException("This provider has no built-in upsert strategy. Use explicit SQL with ExecuteBatch.")
        };
        KeyProbe = UniqueKeyProbe.Create(session, map, operation);
        if (driver == "Npgsql.NpgsqlConnection" && operation == BulkOperation.Upsert)
            FixedParameters = Columns.All(c => PreparedUpsert.TypeOf(c.Type).HasValue);
        if (session.Dialect == SqliteDialect.Instance || session.Dialect == SqlServerDialect.Instance ||
            session.Dialect == GenericDialect.Instance)
            for (int i = 0; i < Names.Length; i++) Names[i] = session.Dialect.GetParameterName(Names[i]);
    }

    private string? _protected;
    internal string ProtectedPostgres => _protected ??=
        $"SAVEPOINT {PostgresUpsert.Savepoint}; {Statement}; RELEASE SAVEPOINT {PostgresUpsert.Savepoint}";
}
