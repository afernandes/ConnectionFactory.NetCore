using System.Data.Common;

namespace TramaSql;

/// <summary>Writes one block in the supplied transaction. Do not commit, dispose or retain the inputs.</summary>
public interface IBulkInsertProvider
{
    bool Supports(DbConnection connection);
    long? Write(DbConnection connection, DbTransaction transaction, BulkBlock block, int? timeout);
    ValueTask<long?> WriteAsync(DbConnection connection, DbTransaction transaction, BulkBlock block,
        int? timeout, CancellationToken cancellationToken);
}
