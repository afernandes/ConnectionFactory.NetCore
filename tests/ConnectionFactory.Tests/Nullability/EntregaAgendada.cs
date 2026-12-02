namespace ConnectionFactory.Tests;

public sealed record EntregaAgendada(long Id, int? Volumes, decimal? Frete, DateTimeOffset? PrevistaEm, string? Observacao);
