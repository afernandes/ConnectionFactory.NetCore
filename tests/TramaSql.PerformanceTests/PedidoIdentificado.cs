using System.ComponentModel.DataAnnotations.Schema;

namespace TramaSql.PerformanceTests;

public sealed record PedidoIdentificado([property: Column("codigo")] long Id, string Nome);
