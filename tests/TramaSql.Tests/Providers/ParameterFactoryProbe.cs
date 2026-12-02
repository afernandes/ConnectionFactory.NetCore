using System.Data.Common;

namespace TramaSql.Tests;

internal sealed class ParameterFactoryProbe(Func<DbCommand, string, object, TramaSqlParameter?, DbParameter?> create)
    : IProviderParameterFactory
{
    public DbParameter? CreateParameter(DbCommand command, string name, object value, TramaSqlParameter? definition) =>
        create(command, name, value, definition);
}
