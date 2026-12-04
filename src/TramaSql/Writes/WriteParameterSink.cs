using System.Data;
using System.Data.Common;

namespace TramaSql;

internal sealed class WriteParameterSink(SessionOptions options) : ISqlParameterSink
{
    private DbCommand? _command;
    private DbBatchCommand? _batch;
    private int _position;
    private bool _reuse;
    private bool _explicit;
    private List<(TramaSqlParameter Target, DbParameter Bound)>? _unused;

    internal void Start(DbCommand? command, DbBatchCommand? batch, bool reuse)
    {
        _command = command;
        _batch = batch;
        _position = 0;
        _reuse = reuse && !_explicit;
        _explicit = false;
        if (!_reuse) command?.Parameters.Clear();
    }

    public void BindInput(string name, object? value, ISqlDialect dialect)
    {
        if (_batch != null)
        {
            var parameter = _batch.CreateParameter();
            parameter.ParameterName = dialect.GetParameterName(name);
            parameter.Value = ConvertValue(value);
            parameter.IsNullable = true;
            _batch.Parameters.Add(parameter);
            return;
        }
        if (_reuse && _position < _command!.Parameters.Count)
        {
            var parameter = _command.Parameters[_position];
            if (parameter.ParameterName == dialect.GetParameterName(name))
            {
                parameter.Value = ConvertValue(value);
                _position++;
                return;
            }
            Trim();
        }
        SqlCommandBinding.AddInput(_command!, options, dialect, name, value);
        _position++;
    }

    public void Bind(TramaSqlParameter parameter, ISqlDialect dialect)
    {
        _explicit = true;
        if (_batch != null)
        {
            var bound = _batch.CreateParameter();
            bound.ParameterName = dialect.GetParameterName(parameter.ParamName);
            bound.Value = ConvertValue(parameter.ParamValue);
            parameter.ApplyMetadata(bound);
            if (bound.Direction != ParameterDirection.Input) throw OutputError();
            _batch.Parameters.Add(bound);
        }
        else
        {
            Trim();
            _reuse = false;
            SqlCommandBinding.AddParameter(_command!, options, dialect, parameter, ref _unused);
            if (_unused != null) throw OutputError();
            _position++;
        }
    }

    private static NotSupportedException OutputError() => new("Use ExecuteMany for per-item output parameters.");

    private object ConvertValue(object? value) =>
        value is null or DBNull ? DBNull.Value : options.Converters?.ToProvider(value) ?? value;

    internal void Trim()
    {
        if (_reuse)
            while (_command!.Parameters.Count > _position)
                _command.Parameters.RemoveAt(_command.Parameters.Count - 1);
    }
}
