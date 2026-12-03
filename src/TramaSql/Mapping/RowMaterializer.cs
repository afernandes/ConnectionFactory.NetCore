using System.Data;
using System.Data.Common;
using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

namespace TramaSql;

internal static class RowMaterializer<T>
{
    internal static Func<IDataRecord, T> Create(IDataRecord schema, bool strict, TypeConverters? converters)
    {
        var type = typeof(T);
        if (schema.FieldCount == 0) throw new TramaSqlException($"No result columns for {type.Name}.");
        if (converters?.Reader(type) is { } scalar)
            return row => DataValue.ReadConverted<T>(row, 0, type.Name, strict && type.IsValueType && Nullable.GetUnderlyingType(type) == null, scalar);
        if (DataValue.IsScalar(Nullable.GetUnderlyingType(type) ?? type))
            return row => DataValue.Read<T>(row, 0, type.Name, strict && type.IsValueType && Nullable.GetUnderlyingType(type) == null);

        var projection = ProjectionResolver.Resolve(type, schema, strict);
        if (converters == null && type.IsClass && !type.IsAbstract && projection.Constructor != null && projection.Arguments.Count == 0 && RuntimeFeature.IsDynamicCodeCompiled)
            return EmitPropertyReader(projection, schema, strict);
        return CompileConstructor(projection, schema, strict, converters);
    }

    private static Func<IDataRecord, T> EmitPropertyReader(ObjectProjection projection, IDataRecord schema, bool strict)
    {
        Type[] arguments = strict ? [typeof(ObjectProjection), typeof(IDataRecord)] : [typeof(IDataRecord)];
        var method = new DynamicMethod("Read_" + typeof(T).Name, typeof(T), arguments,
            typeof(RowMapper<T>).Module, skipVisibility: true);
        var il = method.GetILGenerator();
        var entity = il.DeclareLocal(typeof(T));
        MethodInfo? defaultRead = null;
        MethodInfo? sqlRead = null;
        var sqlite = SqliteStorageClass.For(schema.GetType());
        bool sqlServer = schema.GetType().FullName == "Microsoft.Data.SqlClient.SqlDataReader";
        var loadRow = strict ? OpCodes.Ldarg_1 : OpCodes.Ldarg_0;

        il.Emit(OpCodes.Newobj, projection.Constructor!);
        il.Emit(OpCodes.Stloc, entity);
        for (int index = 0; index < projection.Setters.Count; index++)
        {
            var (property, ordinal) = projection.Setters[index];
            if (sqlServer && SqlServerIntegerReader.EmitSetter(il, schema, loadRow, entity, property, ordinal, index, strict))
                continue;
            var next = il.DefineLabel();
            sqlite?.EmitSetter(il, loadRow, entity, property, ordinal, next);
            if (strict) il.Emit(OpCodes.Ldloc, entity);
            il.Emit(loadRow);
            il.Emit(OpCodes.Ldc_I4, ordinal);
            il.Emit(OpCodes.Ldstr, property.Name);
            var read = CanReadSqlProperty(schema, ordinal, property.PropertyType)
                ? sqlRead ??= typeof(DataValue).GetMethod(strict ? nameof(DataValue.ReadSqlProperty) : nameof(DataValue.TryReadSqlCompatible))!
                : defaultRead ??= typeof(DataValue).GetMethod(strict ? nameof(DataValue.ReadProperty) : nameof(DataValue.TryReadCompatible))!;
            var readProperty = read.MakeGenericMethod(property.PropertyType);
            if (strict)
            {
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldc_I4, index);
                il.Emit(OpCodes.Call, readProperty);
                il.Emit(OpCodes.Callvirt, property.SetMethod!);
                il.MarkLabel(next);
                continue;
            }

            // if (TryReadCompatible(row, ordinal, member, out value)) entity.Property = value;
            var value = il.DeclareLocal(property.PropertyType);
            il.Emit(OpCodes.Ldloca, value);
            il.Emit(OpCodes.Call, readProperty);
            il.Emit(OpCodes.Brfalse, next);
            il.Emit(OpCodes.Ldloc, entity);
            il.Emit(OpCodes.Ldloc, value);
            il.Emit(OpCodes.Callvirt, property.SetMethod!);
            il.MarkLabel(next);
        }

        il.Emit(OpCodes.Ldloc, entity);
        il.Emit(OpCodes.Ret);
        return strict
            ? method.CreateDelegate<Func<IDataRecord, T>>(projection)
            : method.CreateDelegate<Func<IDataRecord, T>>();
    }

    private static Func<IDataRecord, T> CompileConstructor(ObjectProjection projection, IDataRecord schema, bool strict, TypeConverters? converters)
    {
        var row = Expression.Parameter(typeof(IDataRecord), "row");
        var target = Expression.Variable(typeof(T), "target");
        var arguments = new List<Expression>();
        foreach (var (parameter, ordinal, rejectNull) in projection.Arguments)
        {
            if (!ordinal.HasValue)
            {
                arguments.Add(Expression.Constant(parameter.DefaultValue, parameter.ParameterType));
                continue;
            }

            var converter = converters?.Reader(parameter.ParameterType);
            arguments.Add(strict && converter == null && CanReadSqlProperty(schema, ordinal.Value, parameter.ParameterType)
                ? Expression.Call(typeof(DataValue), nameof(DataValue.ReadSqlArgument), [parameter.ParameterType],
                    row, Expression.Constant(ordinal.Value), Expression.Constant(parameter.Name!), Expression.Constant(rejectNull))
                : Read(row, ordinal.Value, parameter.Name!, parameter.ParameterType, rejectNull, converter));
        }

        var expressions = new List<Expression>
        {
            Expression.Assign(target, projection.Constructor == null ? Expression.New(typeof(T)) : Expression.New(projection.Constructor, arguments))
        };
        for (int index = 0; index < projection.Setters.Count; index++)
        {
            var (property, ordinal) = projection.Setters[index];
            var destination = Expression.Property(target, property);
            if (converters?.Reader(property.PropertyType) is { } converter)
            {
                var required = strict && projection.RejectsNull(index);
                var assign = Expression.Assign(destination, Read(row, ordinal, property.Name, property.PropertyType, required, converter));
                expressions.Add(strict ? assign : Expression.IfThen(
                    Expression.Not(Expression.Call(row, nameof(IDataRecord.IsDBNull), null, Expression.Constant(ordinal))), assign));
                continue;
            }
            if (strict)
            {
                var readerName = CanReadSqlProperty(schema, ordinal, property.PropertyType)
                    ? nameof(DataValue.ReadSqlProperty) : nameof(DataValue.ReadProperty);
                var read = Expression.Call(typeof(DataValue), readerName, [property.PropertyType],
                    row, Expression.Constant(ordinal), Expression.Constant(property.Name),
                    Expression.Constant(projection), Expression.Constant(index));
                expressions.Add(Expression.Assign(destination, read));
                continue;
            }

            var value = Expression.Variable(property.PropertyType, "value");
            var compatibleReader = CanReadSqlProperty(schema, ordinal, property.PropertyType)
                ? nameof(DataValue.TryReadSqlCompatible) : nameof(DataValue.TryReadCompatible);
            var hasValue = Expression.Call(typeof(DataValue), compatibleReader, [property.PropertyType],
                row, Expression.Constant(ordinal), Expression.Constant(property.Name), value);
            expressions.Add(Expression.Block([value], Expression.IfThen(hasValue, Expression.Assign(destination, value))));
        }

        expressions.Add(target);
        return Expression.Lambda<Func<IDataRecord, T>>(Expression.Block([target], expressions), row)
            .Compile(preferInterpretation: !RuntimeFeature.IsDynamicCodeSupported);
    }

    private static bool CanReadSqlProperty(IDataRecord schema, int ordinal, Type type)
    {
        // SqlClient exposes fixed column types. Other readers, including SQLite,
        // can return different CLR types on successive rows of the same column.
        return (type == typeof(string) || type == typeof(long) || type == typeof(int) || type == typeof(short) || type == typeof(byte))
            && schema is DbDataReader
            && schema.GetType().FullName == "Microsoft.Data.SqlClient.SqlDataReader"
            && schema.GetFieldType(ordinal) == type;
    }

    private static MethodCallExpression Read(ParameterExpression row, int ordinal, string member, Type type, bool required, Func<object, object>? converter) =>
        converter != null
            ? Expression.Call(typeof(DataValue), nameof(DataValue.ReadConverted), [type],
                row, Expression.Constant(ordinal), Expression.Constant(member), Expression.Constant(required), Expression.Constant(converter))
            : Expression.Call(typeof(DataValue), nameof(DataValue.Read), [type],
            row, Expression.Constant(ordinal), Expression.Constant(member), Expression.Constant(required));
}
