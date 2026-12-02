using System.Data.Common;
using Microsoft.Extensions.Logging;

namespace ConnectionFactory;

public sealed record SessionOptions
{
    internal static readonly SessionOptions Default = new();

    public bool StrictMapping { get; init; }
    public TypeConverters? Converters { get; init; }
    public ITransactionStateInspector? TransactionStateInspector { get; init; }
    public IProviderParameterFactory? ParameterFactory { get; init; }
    public ILogger? Logger { get; init; }

    /// <summary>Runs after standard provider configuration and parameter binding, before execution.</summary>
    public Action<DbCommand>? ConfigureCommand { get; init; }
}
