using System.Collections;
using System.Runtime.CompilerServices;

namespace TramaSql;

internal static class ParameterBinder
{
    private static readonly ConditionalWeakTable<Type, ParameterAccessors> Properties = new();

    internal static void Bind(object? source, ISqlParameterSink sink, ISqlDialect dialect)
    {
        switch (source)
        {
            case null:
                return;
            case TramaSqlParameter parameter:
                sink.Bind(parameter, dialect);
                return;
            case IEnumerable<TramaSqlParameter> parameters:
                foreach (var item in parameters)
                    sink.Bind(item, dialect);
                return;
            case IEnumerable<KeyValuePair<string, object?>> pairs:
                foreach (var pair in pairs)
                    sink.BindInput(pair.Key, pair.Value, dialect);
                return;
            case IDictionary dictionary:
                foreach (string key in dictionary.Keys)
                    sink.BindInput(key, dictionary[key], dialect);
                return;
            case IEnumerable:
                throw new ArgumentException("A collection of rows requires ExecuteMany or ExecuteManyAsync. For IN lists use Sql.List.", nameof(source));
        }

        Properties.GetValue(source.GetType(), static type => new ParameterAccessors(type)).Bind(source, sink, dialect);
    }
}
