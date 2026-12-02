using System.Runtime.CompilerServices;

namespace TramaSql;

internal static class ScopedProjectionCache<T>
{
    internal static readonly ConditionalWeakTable<TypeConverters, ProjectionCache<T>> Plans = new();
}
