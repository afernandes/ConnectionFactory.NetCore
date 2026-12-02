using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace TramaSql;

internal static class ProjectionResolver
{
    internal static ObjectProjection Resolve(Type type, IDataRecord schema, bool strict)
    {
        var properties = type.GetProperties(BindingFlags.Instance | BindingFlags.Public);
        var constructor = type.IsClass ? type.GetConstructor(Type.EmptyTypes) : null;
        if (constructor != null && properties.Length == schema.FieldCount && properties.Length <= 16 &&
            TryMatchInOrder(properties, schema, constructor) is { } projection)
            return projection;

        return ResolveByName(type, schema, strict, properties, constructor);
    }

    private static ObjectProjection? TryMatchInOrder(PropertyInfo[] properties, IDataRecord schema, ConstructorInfo constructor)
    {
        // Small, fully projected classes can bind by position after validating every
        // name. Limit the pairwise duplicate check to keep wide projections linear.
        for (int i = 0; i < properties.Length; i++)
        {
            var property = properties[i];
            if (property.SetMethod?.IsPublic != true || property.GetIndexParameters().Length != 0 ||
                !string.Equals(property.Name, schema.GetName(i), StringComparison.OrdinalIgnoreCase) ||
                property.IsDefined(typeof(NotMappedAttribute)) || property.IsDefined(typeof(ColumnAttribute)))
                return null;

            for (int previous = 0; previous < i; previous++)
                if (string.Equals(properties[previous].Name, property.Name, StringComparison.OrdinalIgnoreCase))
                    return null;
        }

        var setters = new (PropertyInfo, int)[properties.Length];
        for (int i = 0; i < properties.Length; i++)
            setters[i] = (properties[i], i);
        return new ObjectProjection(constructor, [], setters);
    }

    private static ObjectProjection ResolveByName(Type type, IDataRecord schema, bool strict, PropertyInfo[] properties,
        ConstructorInfo? constructor)
    {
        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int ordinal = 0; ordinal < schema.FieldCount; ordinal++)
        {
            var name = schema.GetName(ordinal);
            if (!columns.TryAdd(name, ordinal) && strict)
                throw new TramaSqlException($"Ambiguous column '{name}' at ordinal {ordinal} for {type.Name}.");
        }

        var members = new Dictionary<string, PropertyInfo>(properties.Length, StringComparer.OrdinalIgnoreCase);
        foreach (var property in properties)
            if (property.GetIndexParameters().Length == 0 && !property.IsDefined(typeof(NotMappedAttribute)))
                members.Add(property.Name, property);
        string Column(string name) => members.TryGetValue(name, out var property)
            ? property.GetCustomAttribute<ColumnAttribute>()?.Name ?? name : name;

        constructor ??= SelectConstructor(type, members, columns, Column, strict);
        NullabilityInfoContext? nullability = null;
        var parameters = constructor?.GetParameters() ?? [];
        var arguments = new (ParameterInfo, int?, bool)[parameters.Length];
        var bound = parameters.Length == 0 ? null : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < parameters.Length; i++)
        {
            var parameter = parameters[i];
            bound!.Add(parameter.Name!);
            arguments[i] = (parameter, columns.TryGetValue(Column(parameter.Name!), out var ordinal) ? ordinal : null,
                strict && (nullability ??= new NullabilityInfoContext()).Create(parameter).ReadState == NullabilityState.NotNull);
        }

        var setters = new List<(PropertyInfo, int)>();
        foreach (var property in members.Values)
        {
            if (property.SetMethod?.IsPublic != true || bound?.Contains(property.Name) == true) continue;
            string name = Column(property.Name);
            if (columns.TryGetValue(name, out int ordinal))
                setters.Add((property, ordinal));
            else if (strict && (property.IsDefined(typeof(RequiredMemberAttribute)) ||
                (nullability ??= new NullabilityInfoContext()).Create(property).WriteState == NullabilityState.NotNull))
                throw new TramaSqlException($"Missing column '{name}' for {type.Name}.{property.Name} ({property.PropertyType.Name}).");
        }
        return new ObjectProjection(constructor, arguments, setters);
    }

    private static ConstructorInfo? SelectConstructor(Type type, Dictionary<string, PropertyInfo> members,
        Dictionary<string, int> columns, Func<string, string> column, bool strict)
    {
        var constructors = type.GetConstructors();
        bool requireArguments = strict && type.IsValueType && RequiresConstructorBinding(members, constructors);
        if (!requireArguments)
        {
            var empty = Array.Find(constructors, candidate => candidate.GetParameters().Length == 0);
            if (empty != null) return empty;
        }

        var candidates = constructors.OrderByDescending(candidate => candidate.GetParameters().Length);
        foreach (var candidate in candidates)
        {
            var parameters = candidate.GetParameters();
            if (parameters.Length > 0 && parameters.All(parameter =>
                columns.ContainsKey(column(parameter.Name!)) || parameter.HasDefaultValue))
                return candidate;
        }
        if (type.IsValueType && !requireArguments) return null;

        var missing = candidates.FirstOrDefault()?.GetParameters().Select(parameter => column(parameter.Name!))
            .Where(name => !columns.ContainsKey(name)).ToArray();
        var detail = missing is { Length: > 0 } ? $" Missing columns: {string.Join(", ", missing)}." : "";
        throw new TramaSqlException($"No matching public constructor for {type.Name}.{detail}");
    }

    private static bool RequiresConstructorBinding(Dictionary<string, PropertyInfo> members, ConstructorInfo[] constructors)
    {
        if (members.Values.All(property => property.SetMethod?.IsPublic != true))
            return members.Count > 0 || constructors.Any(candidate => candidate.GetParameters().Length > 0);

        // A mixed struct can have both writable properties and members initialized only by its constructor.
        return constructors.Any(candidate => candidate.GetParameters().Any(parameter =>
            members.TryGetValue(parameter.Name!, out var member) && member.SetMethod?.IsPublic != true));
    }
}
