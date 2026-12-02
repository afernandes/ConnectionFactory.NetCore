namespace TramaSql.Tests;

internal sealed class ParameterOnlyDialect : ISqlDialect
{
    public string ParameterPrefix => ":";
    public string CreateParameterName(string name) => ParameterPrefix + name;
}
