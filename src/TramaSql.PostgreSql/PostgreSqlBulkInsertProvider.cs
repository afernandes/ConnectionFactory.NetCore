using System.Data.Common;
using Npgsql;

namespace TramaSql;

public sealed class PostgreSqlBulkInsertProvider : IBulkInsertProvider
{
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<BulkBlock, string[]> _types = new();
    public bool Supports(DbConnection connection) => connection is NpgsqlConnection;

    public long? Write(DbConnection connection, DbTransaction transaction, BulkBlock block, int? timeout) =>
        Copy(connection, transaction, block, timeout, false, default).GetAwaiter().GetResult();

    public ValueTask<long?> WriteAsync(DbConnection connection, DbTransaction transaction, BulkBlock block,
        int? timeout, CancellationToken cancellationToken) =>
        Copy(connection, transaction, block, timeout, true, cancellationToken);

    private async ValueTask<long?> Copy(DbConnection connection, DbTransaction transaction, BulkBlock block,
        int? timeout, bool asyncIO, CancellationToken token)
    {
        var db = (NpgsqlConnection)connection;
        string table = (block.Schema == null ? "" : $"\"{block.Schema}\".") + $"\"{block.Table}\"";
        string fields = string.Join(", ", block.Columns.Select(c => $"\"{c}\""));
        // Resolve binary types from the actual target once per operation, including enum and array types.
        if (!_types.TryGetValue(block, out var types))
        {
            using var query = new NpgsqlCommand($"SELECT {fields} FROM {table} WHERE false", db, (NpgsqlTransaction)transaction);
            if (timeout.HasValue) query.CommandTimeout = timeout.Value;
            using var reader = asyncIO ? await query.ExecuteReaderAsync(token).ConfigureAwait(false) : query.ExecuteReader();
            types = new string[reader.FieldCount];
            for (int i = 0; i < types.Length; i++)
            {
                var type = reader.GetPostgresType(i);
                types[i] = type.Namespace + "." + type.InternalName;
            }
            _types.Add(block, types);
        }
        string sql = $"COPY {table} ({fields}) FROM STDIN (FORMAT BINARY)";
        var importer = asyncIO ? await db.BeginBinaryImportAsync(sql, token).ConfigureAwait(false) : db.BeginBinaryImport(sql);
        try
        {
            if (timeout.HasValue) importer.Timeout = TimeSpan.FromSeconds(timeout.Value);
            for (int r = 0; r < block.Count; r++)
            {
                if (asyncIO) await importer.StartRowAsync(token).ConfigureAwait(false);
                else importer.StartRow();
                for (int c = 0; c < types.Length; c++)
                {
                    var value = block[r, c];
                    if (value is null or DBNull)
                    {
                        if (asyncIO) await importer.WriteNullAsync(token).ConfigureAwait(false);
                        else importer.WriteNull();
                    }
                    else if (asyncIO) await importer.WriteAsync(value, types[c], token).ConfigureAwait(false);
                    else importer.Write(value, types[c]);
                }
            }
            return checked((long)(asyncIO ? await importer.CompleteAsync(token).ConfigureAwait(false) : importer.Complete()));
        }
        finally
        {
            if (asyncIO) await importer.DisposeAsync().ConfigureAwait(false);
            else importer.Dispose();
        }
    }
}
