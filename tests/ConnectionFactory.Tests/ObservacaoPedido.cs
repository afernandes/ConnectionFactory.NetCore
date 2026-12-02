using System.Diagnostics.CodeAnalysis;

namespace ConnectionFactory.Tests;

public sealed class ObservacaoPedido
{
    [AllowNull]
    public string Descricao { get; set; } = string.Empty;

    [DisallowNull]
    public string? Codigo { get; set; }
}
