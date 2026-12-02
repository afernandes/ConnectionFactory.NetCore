using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace ConnectionFactory;

internal sealed class ParameterAccessors(Type type)
{
    private readonly PropertyInfo[] _properties = Array.FindAll(type.GetProperties(BindingFlags.Public | BindingFlags.Instance),
        property => property.GetMethod?.IsPublic == true && property.GetIndexParameters().Length == 0);
    private Action<object, ISqlParameterSink, ISqlDialect>? _bind;
    private int _remaining = 16;

    internal void Bind(object source, ISqlParameterSink sink, ISqlDialect dialect)
    {
        var bind = Volatile.Read(ref _bind);
        if (bind != null)
        {
            bind(source, sink, dialect);
            return;
        }

        BindReflectively(source, sink, dialect);

        if (RuntimeFeature.IsDynamicCodeCompiled && Volatile.Read(ref _remaining) > 0 &&
            Interlocked.Decrement(ref _remaining) == 0)
            Volatile.Write(ref _bind, Compile());
    }

    private void BindReflectively(object source, ISqlParameterSink sink, ISqlDialect dialect)
    {
        foreach (var property in _properties)
            sink.BindInput(property.Name, property.GetValue(source), dialect);
    }

    private Action<object, ISqlParameterSink, ISqlDialect> Compile()
    {
        if (_properties.Any(property => property.PropertyType.IsByRef || property.PropertyType.IsPointer ||
            property.PropertyType.IsByRefLike))
            return BindReflectively;

        var source = Expression.Parameter(typeof(object));
        var sink = Expression.Parameter(typeof(ISqlParameterSink));
        var dialect = Expression.Parameter(typeof(ISqlDialect));
        var target = Expression.Convert(source, type);
        var calls = _properties.Select(property => Expression.Call(sink, nameof(ISqlParameterSink.BindInput), null,
            Expression.Constant(property.Name), Expression.Convert(Expression.Property(target, property), typeof(object)), dialect));
        return Expression.Lambda<Action<object, ISqlParameterSink, ISqlDialect>>(Expression.Block(calls), source, sink, dialect).Compile();
    }
}
