namespace TramaSql;

internal interface ISqlParameterSink
{
    void BindInput(string name, object? value, ISqlDialect dialect) =>
        Bind(new TramaSqlParameter(name, value), dialect);

    void Bind(TramaSqlParameter parameter, ISqlDialect dialect);
}
