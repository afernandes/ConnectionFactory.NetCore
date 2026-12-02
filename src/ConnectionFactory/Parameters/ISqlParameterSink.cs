namespace ConnectionFactory;

internal interface ISqlParameterSink
{
    void BindInput(string name, object? value, ISqlDialect dialect) =>
        Bind(new CfParameter(name, value), dialect);

    void Bind(CfParameter parameter, ISqlDialect dialect);
}
