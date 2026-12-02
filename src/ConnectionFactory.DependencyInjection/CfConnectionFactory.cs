using System.Data.Common;

namespace ConnectionFactory.DependencyInjection;

internal sealed class CfConnectionFactory(
    Func<DbConnection> createConnection,
    ISqlDialect? dialect,
    SessionOptions options) : ICfConnectionFactory
{
    public ICfConnection CreateSession()
    {
        var connection = createConnection()
            ?? throw new InvalidOperationException("The connection factory returned null.");
        try
        {
            return new CfConnection(connection, dialect) { Options = options };
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}
