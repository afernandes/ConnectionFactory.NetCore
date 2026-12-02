using System.Data.Common;
using System.Text.Json;
using ConnectionFactory;
using Npgsql;
using NpgsqlTypes;

namespace PostgreSqlSample.Adapter;

internal sealed class JsonbParameterFactory : IProviderParameterFactory
{
    public DbParameter? CreateParameter(DbCommand command, string name, object value, CfParameter? definition) =>
        value is JsonElement json
            ? new NpgsqlParameter(name, NpgsqlDbType.Jsonb) { Value = json.GetRawText() }
            : null;
}
