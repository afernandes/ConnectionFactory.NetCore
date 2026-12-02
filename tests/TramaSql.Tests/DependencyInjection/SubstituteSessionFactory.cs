namespace TramaSql.Tests;

internal sealed class SubstituteSessionFactory : ITramaSqlConnectionFactory
{
    internal int Created { get; private set; }

    public ITramaSqlConnection CreateSession()
    {
        Created++;
        return DelegatingSessionProxy.Wrap(new TramaSqlConnection(new CountingSqliteConnection()));
    }
}
