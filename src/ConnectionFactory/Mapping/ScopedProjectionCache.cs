using System.Runtime.CompilerServices;

namespace ConnectionFactory;

internal static class ScopedProjectionCache<T>
{
    internal static readonly ConditionalWeakTable<TypeConverters, ProjectionCache<T>> Plans = new();
}
