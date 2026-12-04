using System.Data.Common;
using Oracle.ManagedDataAccess.Client;

namespace TramaSql;

public sealed class OracleBulkInsertProvider : IBulkInsertProvider
{
    public bool Supports(DbConnection connection) => connection is OracleConnection;

    public long? Write(DbConnection connection, DbTransaction transaction, BulkBlock block, int? timeout) =>
        Copy(connection, transaction, block, timeout, false, default).GetAwaiter().GetResult();

    public ValueTask<long?> WriteAsync(DbConnection connection, DbTransaction transaction, BulkBlock block,
        int? timeout, CancellationToken cancellationToken) =>
        Copy(connection, transaction, block, timeout, true, cancellationToken);

    private async ValueTask<long?> Copy(DbConnection connection, DbTransaction transaction, BulkBlock block,
        int? timeout, bool asyncIO, CancellationToken token)
    {
        using var command = ((OracleConnection)connection).CreateCommand();
        command.Transaction = (OracleTransaction)transaction;
        command.BindByName = true;
        command.ArrayBindCount = block.Count;
        if (timeout.HasValue) command.CommandTimeout = timeout.Value;
        string table = (block.Schema == null ? "" : $"\"{block.Schema}\".") + $"\"{block.Table}\"";
        string fields = string.Join(", ", block.Columns.Select(c => $"\"{c}\""));
        var slots = new string[block.Columns.Count];
        for (int c = 0; c < slots.Length; c++)
        {
            string name = $"p{c}";
            slots[c] = ":" + name;
            var values = Array.CreateInstance(block.FieldTypes[c], block.Count);
            var status = new OracleParameterStatus[block.Count];
            for (int r = 0; r < block.Count; r++)
            {
                var value = block[r, c];
                if (value is null or DBNull) status[r] = OracleParameterStatus.NullInsert;
                else values.SetValue(value, r);
            }
            command.Parameters.Add(new OracleParameter { ParameterName = name, Value = values, ArrayBindStatus = status });
        }
        command.CommandText = $"INSERT INTO {table} ({fields}) VALUES ({string.Join(", ", slots)})";
        return asyncIO ? await command.ExecuteNonQueryAsync(token).ConfigureAwait(false) : command.ExecuteNonQuery();
    }
}
