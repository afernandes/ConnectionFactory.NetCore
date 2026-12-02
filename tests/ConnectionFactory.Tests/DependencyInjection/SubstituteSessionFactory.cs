namespace ConnectionFactory.Tests;

internal sealed class SubstituteSessionFactory : ICfConnectionFactory
{
    internal int Created { get; private set; }

    public ICfConnection CreateSession()
    {
        Created++;
        return DelegatingSessionProxy.Wrap(new CfConnection(new CountingSqliteConnection()));
    }
}
