using System.Data.Common;
using MySqlConnector;

namespace TramaSql;

public sealed class MySqlBulkInsertProvider : IBulkInsertProvider
{
    public bool Supports(DbConnection connection) => connection is MySqlConnection;

    public long? Write(DbConnection connection, DbTransaction transaction, BulkBlock block, int? timeout) =>
        Copy(connection, transaction, block, timeout, false, default).GetAwaiter().GetResult();

    public ValueTask<long?> WriteAsync(DbConnection connection, DbTransaction transaction, BulkBlock block,
        int? timeout, CancellationToken cancellationToken) =>
        Copy(connection, transaction, block, timeout, true, cancellationToken);

    private async ValueTask<long?> Copy(DbConnection connection, DbTransaction transaction, BulkBlock block,
        int? timeout, bool asyncIO, CancellationToken token)
    {
        var copy = new MySqlBulkCopy((MySqlConnection)connection, (MySqlTransaction)transaction)
        {
            DestinationTableName = (block.Schema == null ? "" : $"`{block.Schema}`.") + $"`{block.Table}`"
        };
        if (timeout.HasValue) copy.BulkCopyTimeout = timeout.Value;
        for (int i = 0; i < block.Columns.Count; i++)
            copy.ColumnMappings.Add(new MySqlBulkCopyColumnMapping { SourceOrdinal = i, DestinationColumn = block.Columns[i] });
        using var reader = block.CreateReader();
        var result = asyncIO ? await copy.WriteToServerAsync(reader, token).ConfigureAwait(false) : copy.WriteToServer(reader);
        if (result.Warnings.Count != 0 || result.RowsInserted != block.Count)
            throw new System.Data.DataException("MySQL reported warnings or skipped rows during bulk insert.");
        return result.RowsInserted;
    }
}
