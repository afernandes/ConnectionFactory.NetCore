using System.Data.Common;

namespace ConnectionFactory;

/// <summary>Determines whether a transaction is still active for a session's connection.</summary>
public interface ITransactionStateInspector
{
    /// <param name="command">The command about to be enlisted, or null when inspecting the session itself.</param>
    /// <param name="transaction">The transaction being inspected.</param>
    /// <param name="connection">The session's connection.</param>
    bool IsActive(DbTransaction transaction, DbConnection connection, DbCommand? command);
}
