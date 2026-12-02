using System.Reflection;

namespace ConnectionFactory;

internal sealed class ObjectProjection(
    ConstructorInfo? constructor,
    IReadOnlyList<(ParameterInfo Parameter, int? Ordinal, bool RejectNull)> arguments,
    IReadOnlyList<(PropertyInfo Property, int Ordinal)> setters)
{
    private bool[]? _requiredSetters;

    internal ConstructorInfo? Constructor { get; } = constructor;
    internal IReadOnlyList<(ParameterInfo Parameter, int? Ordinal, bool RejectNull)> Arguments { get; } = arguments;
    internal IReadOnlyList<(PropertyInfo Property, int Ordinal)> Setters { get; } = setters;

    internal bool RejectsNull(int index)
    {
        // Schema validation handles missing columns. Only an actual database NULL
        // needs the write-nullability contract for setters present in the projection.
        var required = Volatile.Read(ref _requiredSetters);
        if (required != null) return required[index];

        var nullability = new NullabilityInfoContext();
        required = new bool[Setters.Count];
        for (int i = 0; i < required.Length; i++)
            required[i] = nullability.Create(Setters[i].Property).WriteState == NullabilityState.NotNull;

        Volatile.Write(ref _requiredSetters, required);
        return required[index];
    }
}
