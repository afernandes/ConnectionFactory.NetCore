namespace TramaSql;

public sealed record WriteOptions
{
    public WriteStrategy Strategy { get; init; }
    /// <summary>Maximum items per block. Null selects a default for the strategy and driver.</summary>
    public int? BatchSize { get; init; }
    public int ParameterLimit { get; init; } = 2000;
    public long PayloadLimit { get; init; } = 4 * 1024 * 1024;
    public int? CommandTimeout { get; init; }
    public bool ValidateSchema { get; init; }
    public bool RequireOneRow { get; init; }

    internal void Validate()
    {
        if (!Enum.IsDefined(Strategy)) throw new ArgumentOutOfRangeException(nameof(Strategy));
        if (BatchSize is int size) ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ParameterLimit);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(PayloadLimit);
        if (CommandTimeout is int timeout) ArgumentOutOfRangeException.ThrowIfNegative(timeout);
    }
}
