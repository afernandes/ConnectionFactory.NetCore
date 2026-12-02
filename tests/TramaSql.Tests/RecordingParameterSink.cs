namespace TramaSql.Tests;

internal sealed class RecordingParameterSink : ISqlParameterSink
{
    internal List<(string Name, object? Value)> Parameters { get; } = [];

    public void Bind(TramaSqlParameter parameter, ISqlDialect dialect) =>
        Parameters.Add((dialect.CreateParameterName(parameter.ParamName), parameter.ParamValue));
}
