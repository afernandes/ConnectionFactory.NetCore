using System.Data;
using System.Reflection;

namespace ConnectionFactory.Tests;

public class CountingReaderProxy : DispatchProxy
{
    public IDataReader Reader { private get; set; } = null!;
    public int ValueReads { get; private set; }
    public int NullProbes { get; private set; }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        if (targetMethod.Name == nameof(IDataRecord.GetValue)) ValueReads++;
        if (targetMethod.Name == nameof(IDataRecord.IsDBNull)) NullProbes++;
        return targetMethod.Invoke(Reader, args);
    }
}
