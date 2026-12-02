using System.Data.Common;

namespace ConnectionFactory.Tests;

internal sealed class ParameterFactoryProbe(Func<DbCommand, string, object, CfParameter?, DbParameter?> create)
    : IProviderParameterFactory
{
    public DbParameter? CreateParameter(DbCommand command, string name, object value, CfParameter? definition) =>
        create(command, name, value, definition);
}
