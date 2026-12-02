using System.Reflection;

namespace ConnectionFactory.Tests;

public class DelegatingSessionProxy : DispatchProxy
{
    private ICfConnection _target = null!;

    internal static ICfConnection Wrap(ICfConnection target)
    {
        var proxy = Create<ICfConnection, DelegatingSessionProxy>();
        ((DelegatingSessionProxy)proxy)._target = target;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        targetMethod!.Invoke(_target, args);
}
