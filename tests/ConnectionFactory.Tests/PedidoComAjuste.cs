namespace ConnectionFactory.Tests;

public sealed record PedidoComAjuste(long Id)
{
    public decimal Ajuste { get; set; } = 3.50m;
}
