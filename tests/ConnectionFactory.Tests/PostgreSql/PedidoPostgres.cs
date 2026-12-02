namespace ConnectionFactory.Tests;

internal sealed record PedidoPostgres(int Id, Guid Codigo, decimal Total, string Nome, string? Nota, DateTimeOffset Criado);
