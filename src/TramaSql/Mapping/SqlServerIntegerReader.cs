using System.Data;
using System.Data.SqlTypes;
using System.Reflection;
using System.Reflection.Emit;

namespace TramaSql;

internal static class SqlServerIntegerReader
{
    // SqlClient's GetSqlIntXX returns the value and the database NULL flag in one read.
    internal static bool EmitSetter(ILGenerator il, IDataRecord schema, OpCode loadRow,
        LocalBuilder entity, PropertyInfo property, int ordinal, int index, bool strict)
    {
        var destination = property.PropertyType;
        var underlying = Nullable.GetUnderlyingType(destination);
        var type = underlying ?? destination;
        var sqlType = type == typeof(int) ? typeof(SqlInt32)
            : type == typeof(long) ? typeof(SqlInt64)
            : type == typeof(short) ? typeof(SqlInt16)
            : type == typeof(byte) ? typeof(SqlByte)
            : null;
        if (sqlType == null || schema.GetFieldType(ordinal) != type) return false;

        var readerType = schema.GetType();
        var getter = readerType.GetMethod("Get" + sqlType.Name, [typeof(int)]);
        if (getter?.ReturnType != sqlType) return false;

        var value = il.DeclareLocal(sqlType);
        var isNull = il.DefineLabel();
        var done = il.DefineLabel();
        il.Emit(loadRow);
        il.Emit(OpCodes.Castclass, readerType);
        il.Emit(OpCodes.Ldc_I4, ordinal);
        il.Emit(OpCodes.Callvirt, getter);
        il.Emit(OpCodes.Stloc, value);
        il.Emit(OpCodes.Ldloca, value);
        il.Emit(OpCodes.Call, sqlType.GetProperty(nameof(INullable.IsNull))!.GetMethod!);
        il.Emit(OpCodes.Brtrue, isNull);

        il.Emit(OpCodes.Ldloc, entity);
        il.Emit(OpCodes.Ldloca, value);
        il.Emit(OpCodes.Call, sqlType.GetProperty("Value")!.GetMethod!);
        if (underlying != null)
            il.Emit(OpCodes.Newobj, destination.GetConstructor([underlying])!);
        il.Emit(OpCodes.Callvirt, property.SetMethod!);
        il.Emit(OpCodes.Br, done);

        il.MarkLabel(isNull);
        if (strict)
        {
            il.Emit(OpCodes.Ldloc, entity);
            il.Emit(loadRow);
            il.Emit(OpCodes.Ldc_I4, ordinal);
            il.Emit(OpCodes.Ldstr, property.Name);
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldc_I4, index);
            il.Emit(OpCodes.Call, typeof(DataValue).GetMethod(nameof(DataValue.ReadNullProperty))!
                .MakeGenericMethod(destination));
            il.Emit(OpCodes.Callvirt, property.SetMethod!);
        }
        il.MarkLabel(done);
        return true;
    }
}
