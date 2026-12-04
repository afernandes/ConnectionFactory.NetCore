namespace TramaSql;

/// <summary>KeyProbe must return at least one row for a valid unique key. Omit it only when the statement enforces uniqueness.</summary>
public sealed record MappedStatement(string Text, string SchemaProbe, string? KeyProbe = null);
