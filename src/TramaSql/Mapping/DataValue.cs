using System.Data;
using System.Data.SqlTypes;
using System.Globalization;

namespace TramaSql;

internal static class DataValue
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    internal static DbType InferDbType(Type type)
    {
        if (type == typeof(Guid)) return DbType.Guid;
        if (type == typeof(byte[])) return DbType.Binary;
        if (type == typeof(DateTimeOffset)) return DbType.DateTimeOffset;
        if (type == typeof(DateOnly)) return DbType.Date;
        if (type == typeof(TimeOnly) || type == typeof(TimeSpan)) return DbType.Time;
        return Type.GetTypeCode(type) switch
        {
            TypeCode.Boolean => DbType.Boolean,
            TypeCode.Byte => DbType.Byte,
            TypeCode.SByte => DbType.SByte,
            TypeCode.Int16 => DbType.Int16,
            TypeCode.UInt16 => DbType.UInt16,
            TypeCode.Int32 => DbType.Int32,
            TypeCode.UInt32 => DbType.UInt32,
            TypeCode.Int64 => DbType.Int64,
            TypeCode.UInt64 => DbType.UInt64,
            TypeCode.Single => DbType.Single,
            TypeCode.Double => DbType.Double,
            TypeCode.Decimal => DbType.Decimal,
            TypeCode.DateTime => DbType.DateTime,
            _ => DbType.String
        };
    }

    internal static bool IsScalar(Type type) =>
        type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal) ||
        type == typeof(Guid) || type == typeof(byte[]) || type == typeof(object) ||
        type == typeof(DateTime) || type == typeof(DateOnly) || type == typeof(TimeOnly) ||
        type == typeof(DateTimeOffset) || type == typeof(TimeSpan);

    internal static T ConvertTo<T>(object? value)
    {
        if (value is null or DBNull) return default!;
        if (value is T exact) return exact;
        Type target = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        object converted;
        if (target.IsEnum)
            converted = value is string name ? Enum.Parse(target, name, true)
                : Enum.ToObject(target, Convert.ChangeType(value, Enum.GetUnderlyingType(target), Invariant));
        else if (target == typeof(Guid))
            converted = value is byte[] bytes ? new Guid(bytes) : Guid.Parse((string)value);
        else if (target == typeof(DateTimeOffset))
            converted = value is DateTime date ? new DateTimeOffset(date) : DateTimeOffset.Parse((string)value, Invariant, DateTimeStyles.RoundtripKind);
        else if (target == typeof(DateOnly))
            converted = value is DateTime day ? DateOnly.FromDateTime(day) : DateOnly.Parse((string)value, Invariant);
        else if (target == typeof(TimeOnly))
            converted = value is TimeSpan time ? TimeOnly.FromTimeSpan(time) : TimeOnly.Parse((string)value, Invariant);
        else if (target == typeof(TimeSpan))
            converted = TimeSpan.Parse((string)value, Invariant);
        else
            converted = Convert.ChangeType(value, target, Invariant);
        return (T)converted;
    }

    public static T Read<T>(IDataRecord row, int ordinal, string member, bool required) =>
        ReadCore<T>(row, ordinal, member, required, null, 0);

    public static T ReadConverted<T>(IDataRecord row, int ordinal, string member, bool required, Func<object, object> convert)
    {
        var value = row.GetValue(ordinal);
        if (value is DBNull) return ReadNull<T>(row, ordinal, member, required, null, 0);
        try { return (T)convert(value); }
        catch (Exception error) when (error is not OperationCanceledException and not OutOfMemoryException)
        {
            throw MappingError<T>(row, ordinal, member, error);
        }
    }

    public static T ReadSqlArgument<T>(IDataRecord row, int ordinal, string member, bool required)
    {
        try
        {
            if (typeof(T) == typeof(string))
                return row.IsDBNull(ordinal) ? ReadNull<T>(row, ordinal, member, required, null, 0) : (T)(object)row.GetString(ordinal);
            return ReadSqlInteger<T>(row, ordinal);
        }
        catch (SqlNullValueException)
        {
            return ReadNull<T>(row, ordinal, member, required, null, 0);
        }
        catch (Exception error) when (error is InvalidCastException or FormatException or OverflowException or ArgumentException)
        {
            throw MappingError<T>(row, ordinal, member, error);
        }
    }

    public static T ReadProperty<T>(IDataRecord row, int ordinal, string member, ObjectProjection projection, int index) =>
        ReadCore<T>(row, ordinal, member, false, projection, index);

    public static T ReadNullProperty<T>(IDataRecord row, int ordinal, string member, ObjectProjection projection, int index) =>
        ReadNull<T>(row, ordinal, member, false, projection, index);

    public static T ReadSqlProperty<T>(IDataRecord row, int ordinal, string member, ObjectProjection projection, int index)
    {
        try
        {
            // A nullable text column may contain many NULLs. Check before calling GetString.
            if (typeof(T) == typeof(string))
                return row.IsDBNull(ordinal)
                    ? ReadNull<T>(row, ordinal, member, false, projection, index)
                    : (T)(object)row.GetString(ordinal);

            // The integer getters signal database NULL in a single call.
            return ReadSqlInteger<T>(row, ordinal);
        }
        catch (SqlNullValueException)
        {
            return ReadNull<T>(row, ordinal, member, false, projection, index);
        }
        catch (Exception error) when (error is InvalidCastException or FormatException or OverflowException or ArgumentException)
        {
            throw MappingError<T>(row, ordinal, member, error);
        }
    }

    private static T ReadSqlInteger<T>(IDataRecord row, int ordinal)
    {
        if (typeof(T) == typeof(long)) return (T)(object)row.GetInt64(ordinal);
        if (typeof(T) == typeof(int)) return (T)(object)row.GetInt32(ordinal);
        if (typeof(T) == typeof(short)) return (T)(object)row.GetInt16(ordinal);
        return (T)(object)row.GetByte(ordinal);
    }

    private static T ReadCore<T>(IDataRecord row, int ordinal, string member, bool required, ObjectProjection? projection, int index)
    {
        try
        {
            var value = row.GetValue(ordinal);
            if (value is DBNull) return ReadNull<T>(row, ordinal, member, required, projection, index);
            return value is T exact ? exact : ConvertTo<T>(value);
        }
        catch (Exception error) when (error is InvalidCastException or FormatException or OverflowException or ArgumentException)
        {
            throw MappingError<T>(row, ordinal, member, error);
        }
    }

    private static T ReadNull<T>(IDataRecord row, int ordinal, string member, bool required, ObjectProjection? projection, int index)
    {
        if (required || projection?.RejectsNull(index) == true)
            throw MappingError<T>(row, ordinal, member, new InvalidCastException("NULL in a required member."));
        return default!;
    }

    public static bool TryReadCompatible<T>(IDataRecord row, int ordinal, string member, out T result)
    {
        try
        {
            var value = row.GetValue(ordinal);
            if (value is DBNull)
            {
                result = default!;
                return false;
            }

            result = value is T exact ? exact : ConvertTo<T>(value);
            return true;
        }
        catch (Exception error) when (error is InvalidCastException or FormatException or OverflowException or ArgumentException)
        {
            throw MappingError<T>(row, ordinal, member, error);
        }
    }

    public static bool TryReadSqlCompatible<T>(IDataRecord row, int ordinal, string member, out T result)
    {
        try
        {
            if (row.IsDBNull(ordinal))
            {
                result = default!;
                return false;
            }

            result = typeof(T) == typeof(string)
                ? (T)(object)row.GetString(ordinal)
                : ReadSqlInteger<T>(row, ordinal);
            return true;
        }
        catch (Exception error) when (error is InvalidCastException or FormatException or OverflowException or ArgumentException)
        {
            throw MappingError<T>(row, ordinal, member, error);
        }
    }

    private static TramaSqlException MappingError<T>(IDataRecord row, int ordinal, string member, Exception error) =>
        new($"Column '{row.GetName(ordinal)}' at ordinal {ordinal}, member '{member}', expected {typeof(T).Name}.", error);
}
