using System.Data;
using System.Data.Common;

namespace TramaSql;

/// <summary>Copies output values after the caller has executed the bound command and closed its reader.</summary>
public sealed class SqlCommandBinding : ISqlParameterSink
{
    private readonly DbCommand _command;
    private readonly SessionOptions _options;
    private List<(TramaSqlParameter Target, DbParameter Bound)>? _outputs;

    internal SqlCommandBinding(DbCommand command, SessionOptions options)
    {
        _command = command;
        _options = options;
    }

    public void CopyOutputValues()
    {
        CopyOutputs(_outputs);
        _outputs = null;
    }

    void ISqlParameterSink.BindInput(string name, object? value, ISqlDialect dialect) =>
        AddInput(_command, _options, dialect, name, value);

    void ISqlParameterSink.Bind(TramaSqlParameter parameter, ISqlDialect dialect) =>
        AddParameter(_command, _options, dialect, parameter, ref _outputs);

    internal static void AddInput(DbCommand command, SessionOptions options, ISqlDialect dialect, string name, object? value)
    {
        var parameter = CreateParameter(command, options, dialect, name, value, null);
        parameter.IsNullable = true;
        command.Parameters.Add(parameter);
    }

    internal static void AddParameter(DbCommand command, SessionOptions options, ISqlDialect dialect, TramaSqlParameter definition,
        ref List<(TramaSqlParameter Target, DbParameter Bound)>? outputs)
    {
        var parameter = CreateParameter(command, options, dialect, definition.ParamName, definition.ParamValue, definition);
        definition.ApplyMetadata(parameter);
        command.Parameters.Add(parameter);
        if (parameter.Direction != ParameterDirection.Input)
            (outputs ??= []).Add((definition, parameter));
    }

    private static DbParameter CreateParameter(DbCommand command, SessionOptions options, ISqlDialect dialect,
        string name, object? value, TramaSqlParameter? definition)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var parameterName = dialect.GetParameterName(name);
        value ??= DBNull.Value;
        var parameter = options.ParameterFactory?.CreateParameter(command, parameterName, value, definition);
        if (parameter != null)
        {
            parameter.ParameterName = parameterName;
            if (definition == null) parameter.Direction = ParameterDirection.Input;
            return parameter;
        }

        parameter = command.CreateParameter();
        parameter.ParameterName = parameterName;
        parameter.Value = value is DBNull ? DBNull.Value : options.Converters?.ToProvider(value) ?? value;
        return parameter;
    }

    internal static void CopyOutputs(List<(TramaSqlParameter Target, DbParameter Bound)>? outputs)
    {
        if (outputs != null)
            foreach (var output in outputs) output.Target.ParamValue = output.Bound.Value;
    }
}
