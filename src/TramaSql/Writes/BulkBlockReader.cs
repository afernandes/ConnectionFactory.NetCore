using System.Collections;
using System.Data.Common;

namespace TramaSql;

internal sealed class BulkBlockReader(BulkBlock block) : DbDataReader
{
    private int _row = -1;
    private bool _closed;
    public override bool IsClosed => _closed;
    public override void Close() => _closed = true;
    public override int FieldCount => block.Columns.Count;
    public override int Depth => 0;
    public override int RecordsAffected => -1;
    public override bool HasRows => block.Count > 0;
    public override bool Read() => !_closed && ++_row < block.Count;
    public override bool NextResult() => false;
    public override IEnumerator GetEnumerator() => new DbEnumerator(this, false);
    public override string GetName(int ordinal) => block.Columns[ordinal];
    public override Type GetFieldType(int ordinal) => block.FieldTypes[ordinal];
    public override string GetDataTypeName(int ordinal) => GetFieldType(ordinal).Name;
    public override object this[string name] => GetValue(GetOrdinal(name));
    public override object this[int ordinal] => GetValue(ordinal);
    public override bool IsDBNull(int ordinal) => GetValue(ordinal) is DBNull;
    public override object GetValue(int ordinal) => block[_row, ordinal] ?? DBNull.Value;

    public override int GetOrdinal(string name)
    {
        for (int i = 0; i < FieldCount; i++)
            if (string.Equals(GetName(i), name, StringComparison.OrdinalIgnoreCase)) return i;
        throw new IndexOutOfRangeException(name);
    }

    public override int GetValues(object[] values)
    {
        int count = Math.Min(FieldCount, values.Length);
        for (int i = 0; i < count; i++) values[i] = GetValue(i);
        return count;
    }

    public override long GetBytes(int ordinal, long offset, byte[]? buffer, int bufferOffset, int length)
    {
        var data = (byte[])GetValue(ordinal);
        if (buffer == null) return data.Length;
        int count = Math.Min(length, data.Length - checked((int)offset));
        Array.Copy(data, offset, buffer, bufferOffset, count);
        return count;
    }

    public override long GetChars(int ordinal, long offset, char[]? buffer, int bufferOffset, int length)
    {
        var data = GetString(ordinal);
        if (buffer == null) return data.Length;
        int count = Math.Min(length, data.Length - checked((int)offset));
        data.CopyTo((int)offset, buffer, bufferOffset, count);
        return count;
    }

    public override bool GetBoolean(int ordinal) => (bool)GetValue(ordinal);
    public override byte GetByte(int ordinal) => (byte)GetValue(ordinal);
    public override char GetChar(int ordinal) => (char)GetValue(ordinal);
    public override DateTime GetDateTime(int ordinal) => (DateTime)GetValue(ordinal);
    public override decimal GetDecimal(int ordinal) => (decimal)GetValue(ordinal);
    public override double GetDouble(int ordinal) => (double)GetValue(ordinal);
    public override float GetFloat(int ordinal) => (float)GetValue(ordinal);
    public override Guid GetGuid(int ordinal) => (Guid)GetValue(ordinal);
    public override short GetInt16(int ordinal) => (short)GetValue(ordinal);
    public override int GetInt32(int ordinal) => (int)GetValue(ordinal);
    public override long GetInt64(int ordinal) => (long)GetValue(ordinal);
    public override string GetString(int ordinal) => (string)GetValue(ordinal);
}
