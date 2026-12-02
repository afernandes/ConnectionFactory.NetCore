using System.ComponentModel.DataAnnotations.Schema;

namespace TramaSql.Tests;

public sealed record PedidoResumo([property: Column("codigo")] long Id, decimal Total);
