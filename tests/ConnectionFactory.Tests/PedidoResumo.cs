using System.ComponentModel.DataAnnotations.Schema;

namespace ConnectionFactory.Tests;

public sealed record PedidoResumo([property: Column("codigo")] long Id, decimal Total);
