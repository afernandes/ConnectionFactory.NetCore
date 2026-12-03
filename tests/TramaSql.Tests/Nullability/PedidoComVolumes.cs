using System.Diagnostics.CodeAnalysis;

namespace TramaSql.Tests;

internal sealed class PedidoComVolumes
{
    public int? Volumes { get; set; } = 7;

    [DisallowNull]
    public long? Codigo { get; set; }
}
