namespace TramaSql;

/// <summary>Driver counts may be unknown. Returned values follow input order. An external transaction remains pending.</summary>
public sealed record WriteResult(WriteStrategy Strategy, long Submitted, long? Affected, long Batches,
    IReadOnlyList<object> ReturnedKeys);
