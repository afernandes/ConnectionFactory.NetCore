using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

namespace TramaSql;

internal sealed class SqliteStorageClass(MethodInfo handle, MethodInfo columnType)
{
    private static readonly ConditionalWeakTable<Type, SqliteStorageClass> Readers = new();
    private const string ReaderName = "Microsoft.Data.Sqlite.SqliteDataReader";

    internal static bool IsSqlite(Type type) => type.FullName == ReaderName;

    internal static SqliteStorageClass? For(Type type)
    {
        if (!IsSqlite(type)) return null;
        if (Readers.TryGetValue(type, out var found)) return found;

        // Resolve the public SQLitePCLRaw API from this driver's own load context.
        // Drivers without the API keep the ordinary ADO.NET materializer.
        var getter = type.GetProperty("Handle")?.GetMethod;
        if (getter?.ReturnType.FullName != "SQLitePCL.sqlite3_stmt") return null;
        var raw = getter.ReturnType.Assembly.GetType("SQLitePCL.raw");
        var probe = raw?.GetMethod("sqlite3_column_type", [getter.ReturnType, typeof(int)]);
        if (probe is not { IsStatic: true } || probe.ReturnType != typeof(int)) return null;
        return Readers.GetValue(type, _ => new SqliteStorageClass(getter, probe));
    }

    internal void EmitSetter(ILGenerator il, OpCode loadRow, LocalBuilder entity, PropertyInfo property,
        int ordinal, Label done)
    {
        // Stable SQLite storage-class codes (INTEGER=1, FLOAT=2, TEXT=3).
        var type = property.PropertyType;
        var (storage, read) = type == typeof(long) ? (1, nameof(System.Data.IDataRecord.GetInt64))
            : type == typeof(double) ? (2, nameof(System.Data.IDataRecord.GetDouble))
            : type == typeof(string) ? (3, nameof(System.Data.IDataRecord.GetString)) : default;
        if (read == null) return;

        var ordinary = il.DefineLabel();
        var hasHandle = il.DefineLabel();
        il.Emit(loadRow);
        il.Emit(OpCodes.Castclass, handle.DeclaringType!);
        il.Emit(OpCodes.Callvirt, handle);
        il.Emit(OpCodes.Dup);
        il.Emit(OpCodes.Brtrue, hasHandle);
        il.Emit(OpCodes.Pop);
        il.Emit(OpCodes.Br, ordinary);
        il.MarkLabel(hasHandle);
        il.Emit(OpCodes.Ldc_I4, ordinal);
        il.Emit(OpCodes.Call, columnType);
        il.Emit(OpCodes.Ldc_I4, storage);
        il.Emit(OpCodes.Bne_Un, ordinary);

        // Keep the driver's current-row checks and its text decoding semantics.
        il.Emit(OpCodes.Ldloc, entity);
        il.Emit(loadRow);
        il.Emit(OpCodes.Castclass, handle.DeclaringType!);
        il.Emit(OpCodes.Ldc_I4, ordinal);
        il.Emit(OpCodes.Callvirt, handle.DeclaringType!.GetMethod(read, [typeof(int)])!);
        il.Emit(OpCodes.Callvirt, property.SetMethod!);
        il.Emit(OpCodes.Br, done);
        il.MarkLabel(ordinary);
    }
}
