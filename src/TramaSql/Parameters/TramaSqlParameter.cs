using System.Data;
using System.Data.Common;

namespace TramaSql;

public sealed class TramaSqlParameter : ICloneable
{
    private DbType? _dbType;
    private object _value = DBNull.Value;

    public TramaSqlParameter() : this((string?)null) { }
    public TramaSqlParameter(string? parameterName) => ParamName = parameterName ?? string.Empty;
    public TramaSqlParameter(string? parameterName, object? value) : this(parameterName) => ParamValue = value;
    public TramaSqlParameter(string? parameterName, DbType dbType) : this(parameterName) => _dbType = dbType;
    public TramaSqlParameter(string? parameterName, object? value, DbType dbType) : this(parameterName, dbType) => ParamValue = value;
    public TramaSqlParameter(string? parameterName, DbType parameterType, int parameterSize) : this(parameterName, parameterType) => Size = parameterSize;

    public TramaSqlParameter(string? parameterName, DbType parameterType, int parameterSize,
        ParameterDirection direction, bool isNullable, byte precision, byte scale, object? value)
        : this(parameterName, value, parameterType)
    {
        Size = parameterSize;
        ParamDirection = direction;
        IsNullable = isNullable;
        Precision = precision;
        Scale = scale;
    }

    public TramaSqlParameter(string? parameterName, DbType parameterType, int parameterSize,
        ParameterDirection direction, byte precision, byte scale, object? value)
        : this(parameterName, parameterType, parameterSize, direction, true, precision, scale, value) { }

    public TramaSqlParameter(TramaSqlParameter parameter) : this(parameter.ParamName, parameter.ParamValue)
    {
        _dbType = parameter._dbType;
        Size = parameter.Size;
        ParamDirection = parameter.ParamDirection;
        IsNullable = parameter.IsNullable;
        Precision = parameter.Precision;
        Scale = parameter.Scale;
    }

    public string ParamName { get; set; }
    public object? ParamValue { get => _value; set => _value = value ?? DBNull.Value; }
    public int Size { get; set; }
    public byte Precision { get; set; }
    public byte Scale { get; set; }
    public bool IsNullable { get; set; } = true;
    public ParameterDirection ParamDirection { get; set; } = ParameterDirection.Input;

    public DbType ParamDbType
    {
        get => _dbType ?? DataValue.InferDbType(_value.GetType());
        set => _dbType = value;
    }

    public void ResetDbType() => _dbType = null;
    public object Clone() => new TramaSqlParameter(this);
    public override string ToString() => $"{ParamName} ({ParamDbType})";

    internal void ApplyMetadata(DbParameter parameter)
    {
        if (_dbType.HasValue) parameter.DbType = _dbType.Value;
        parameter.Direction = ParamDirection;
        parameter.IsNullable = IsNullable;
        if (Size != 0) parameter.Size = Size;
        if (Precision != 0) parameter.Precision = Precision;
        if (Scale != 0 || Precision != 0) parameter.Scale = Scale;
    }
}
