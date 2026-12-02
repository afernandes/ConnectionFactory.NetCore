using Microsoft.Extensions.Logging;

namespace ConnectionFactory;

public sealed record QueryOptions
{
    internal bool? MappingOverride { get; private init; }
    public bool StrictMapping
    {
        get => MappingOverride.GetValueOrDefault();
        init => MappingOverride = value;
    }

    public int? CommandTimeout { get; init; }
    public string? OperationName { get; init; }
    internal ILogger? Logger { get; init; }
}
