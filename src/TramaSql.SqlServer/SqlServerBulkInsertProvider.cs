using System.Data.Common;
using Microsoft.Data.SqlClient;

namespace TramaSql;

public sealed class SqlServerBulkInsertProvider : IBulkInsertProvider
{
    public bool Supports(DbConnection connection) => connection is SqlConnection;

    public long? Write(DbConnection connection, DbTransaction transaction, BulkBlock block, int? timeout) =>
        Copy(connection, transaction, block, timeout, false, default).GetAwaiter().GetResult();

    public ValueTask<long?> WriteAsync(DbConnection connection, DbTransaction transaction, BulkBlock block,
        int? timeout, CancellationToken cancellationToken) =>
        Copy(connection, transaction, block, timeout, true, cancellationToken);

    private async ValueTask<long?> Copy(DbConnection connection, DbTransaction transaction, BulkBlock block,
        int? timeout, bool asyncIO, CancellationToken token)
    {
        using var copy = new SqlBulkCopy((SqlConnection)connection,
            SqlBulkCopyOptions.CheckConstraints | SqlBulkCopyOptions.FireTriggers |
            SqlBulkCopyOptions.KeepNulls | SqlBulkCopyOptions.KeepIdentity, (SqlTransaction)transaction)
        {
            DestinationTableName = (block.Schema == null ? "" : $"[{block.Schema}].") + $"[{block.Table}]",
            EnableStreaming = true
        };
        if (timeout.HasValue) copy.BulkCopyTimeout = timeout.Value;
        for (int i = 0; i < block.Columns.Count; i++) copy.ColumnMappings.Add(i, block.Columns[i]);
        using var reader = block.CreateReader();
        if (asyncIO) await copy.WriteToServerAsync(reader, token).ConfigureAwait(false);
        else copy.WriteToServer(reader);
        return copy.RowsCopied;
    }
}
