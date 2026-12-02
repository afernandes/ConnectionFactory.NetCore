namespace ConnectionFactory.Tests;

/// <summary>Valor monetário com duas casas e arredondamento bancário (ABNT).</summary>
public readonly record struct Dinheiro
{
    private Dinheiro(decimal valor) => Valor = valor;

    public decimal Valor { get; }

    public static Dinheiro De(decimal valor) => new(decimal.Round(valor, 2, MidpointRounding.ToEven));

    public Dinheiro Somar(Dinheiro outro) => De(Valor + outro.Valor);

    public override string ToString() => Valor.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
}
