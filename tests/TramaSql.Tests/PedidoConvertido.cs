namespace TramaSql.Tests;

public sealed record PedidoConvertido(PedidoId Id)
{
    public PedidoId? Anterior { get; set; }
}
