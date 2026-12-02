using ConnectionFactory;
using Npgsql;

namespace PostgreSqlSample.Adapter;

public static class PostgreSqlAdapter
{
    public static SessionOptions Options { get; } = new()
    {
        TransactionStateInspector = new PostgreSqlTransactionStateInspector(),
        ParameterFactory = new JsonbParameterFactory()
    };

    public static CfConnection CreateSession(this NpgsqlConnection connection, bool leaveOpen = false) =>
        new(connection, GenericDialect.Instance, leaveOpen) { Options = Options };
}
