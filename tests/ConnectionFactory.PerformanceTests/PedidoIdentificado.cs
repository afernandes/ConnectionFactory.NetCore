using System.ComponentModel.DataAnnotations.Schema;

namespace ConnectionFactory.PerformanceTests;

public sealed record PedidoIdentificado([property: Column("codigo")] long Id, string Nome);
