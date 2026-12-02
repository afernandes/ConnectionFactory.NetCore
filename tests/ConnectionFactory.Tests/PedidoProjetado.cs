using System.ComponentModel.DataAnnotations.Schema;

namespace ConnectionFactory.Tests;

public sealed class PedidoProjetado
{
    [Column("codigo")]
    public long Id { get; set; }
    public decimal Total { get; set; }
    public string? Nota { get; set; }
    [NotMapped]
    public string Origem { get; set; } = "local";
}
