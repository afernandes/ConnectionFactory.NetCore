using System.Reflection;

namespace TramaSql.Tests;

public class DelegatingSessionProxy : DispatchProxy
{
    private ITramaSqlConnection _target = null!;

    internal static ITramaSqlConnection Wrap(ITramaSqlConnection target)
    {
        var proxy = Create<ITramaSqlConnection, DelegatingSessionProxy>();
        ((DelegatingSessionProxy)proxy)._target = target;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        targetMethod!.Invoke(_target, args);
}
