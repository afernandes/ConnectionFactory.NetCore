namespace TramaSql;

/// <summary>Parameter is the SQL placeholder produced by the dialect. Values are bound separately.</summary>
public sealed record WriteField(string Name, string Parameter, ColumnRole Role);
