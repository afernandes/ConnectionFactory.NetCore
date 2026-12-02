namespace ConnectionFactory.Tests;

public sealed class PedidoSituacao
{
    public long Id { get; set; }
    public SituacaoPedido Situacao { get; set; }
    public SituacaoPedido? SituacaoAnterior { get; set; }
}
