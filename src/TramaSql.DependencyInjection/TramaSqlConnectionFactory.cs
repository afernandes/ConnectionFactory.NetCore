using System.Data.Common;

namespace TramaSql.DependencyInjection;

internal sealed class TramaSqlConnectionFactory(
    Func<DbConnection> createConnection,
    ISqlDialect? dialect,
    SessionOptions options) : ITramaSqlConnectionFactory
{
    public ITramaSqlConnection CreateSession()
    {
        var connection = createConnection()
            ?? throw new InvalidOperationException("The connection factory returned null.");
        try
        {
            return new TramaSqlConnection(connection, dialect) { Options = options };
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}
