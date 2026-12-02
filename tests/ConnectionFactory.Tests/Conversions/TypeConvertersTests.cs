using System.Globalization;
using Microsoft.Data.Sqlite;

namespace ConnectionFactory.Tests;

public sealed class TypeConvertersTests
{
    private static readonly TypeConverters Monetarios = TypeConverters.Empty.With(
        valor => Dinheiro.De(Convert.ToDecimal(valor, CultureInfo.InvariantCulture)),
        dinheiro => dinheiro.Valor);

    [Fact]
    public void With_NovoConversor_NaoAlteraInstanciaOriginal()
    {
        var vazio = TypeConverters.Empty;

        var configurado = vazio.With(valor => Dinheiro.De((decimal)valor), dinheiro => dinheiro.Valor);

        Assert.NotSame(vazio, configurado);
        Assert.Null(vazio.Reader(typeof(Dinheiro)));
        Assert.NotNull(configurado.Reader(typeof(Dinheiro)));
    }

    [Fact]
    public void With_MesmoTipoRegistradoDuasVezes_UsaUltimoConversor()
    {
        var conversores = TypeConverters.Empty
            .With(_ => Dinheiro.De(1m), dinheiro => dinheiro.Valor)
            .With(_ => Dinheiro.De(2m), dinheiro => dinheiro.Valor);

        Assert.Equal(Dinheiro.De(2m), conversores.Reader(typeof(Dinheiro))!(0m));
    }

    [Fact]
    public void With_DelegadoNulo_LancaArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => TypeConverters.Empty.With<Dinheiro>(null!, dinheiro => dinheiro.Valor));
        Assert.Throws<ArgumentNullException>(() => TypeConverters.Empty.With<Dinheiro>(valor => Dinheiro.De(0m), null!));
    }

    [Fact]
    public void Reader_TipoAnulavel_UsaConversorDoTipoSubjacente()
    {
        var leitor = Monetarios.Reader(typeof(Dinheiro?));

        Assert.NotNull(leitor);
        Assert.Equal(Dinheiro.De(10.24m), leitor("10.245"));
    }

    [Fact]
    public void ToProvider_TipoSemConversor_RetornaMesmoValor()
    {
        object texto = "sem conversor";

        Assert.Same(texto, Monetarios.ToProvider(texto));
        Assert.Equal(12.5m, Monetarios.ToProvider(Dinheiro.De(12.5m)));
    }

    [Fact]
    public void Query_ValorMonetarioComConversor_IdaEVoltaPreservaCentavos()
    {
        using var session = new CfConnection(new SqliteConnection("Data Source=:memory:"))
        {
            Options = new SessionOptions { Converters = Monetarios }
        };
        session.Open();
        session.Execute("CREATE TABLE lancamento (id integer NOT NULL, valor text NULL)");
        var parcelas = new[] { Dinheiro.De(0.10m), Dinheiro.De(0.20m), Dinheiro.De(33.335m) };

        for (int i = 0; i < parcelas.Length; i++)
            session.Execute(Sql.Text("INSERT INTO lancamento (id, valor) VALUES (@id, @valor)", new { id = i + 1, valor = parcelas[i] }));
        session.Execute(Sql.Text("INSERT INTO lancamento (id, valor) VALUES (4, @valor)", new { valor = (Dinheiro?)null }));

        var lidos = session.Query<Dinheiro?>("SELECT valor FROM lancamento ORDER BY id");
        var total = lidos.Where(valor => valor.HasValue).Aggregate(Dinheiro.De(0m), (soma, valor) => soma.Somar(valor!.Value));

        Assert.Equal([Dinheiro.De(0.10m), Dinheiro.De(0.20m), Dinheiro.De(33.34m), null], lidos);
        Assert.Equal(33.64m, total.Valor);
        Assert.Equal(Dinheiro.De(33.34m), session.QuerySingle<Dinheiro>("SELECT valor FROM lancamento WHERE id = 3"));
    }

    [Fact]
    public void Dinheiro_ValorNoPontoMedio_ArredondaParaParMaisProximo()
    {
        Assert.Equal(2.34m, Dinheiro.De(2.345m).Valor);
        Assert.Equal(2.36m, Dinheiro.De(2.355m).Valor);
        Assert.Equal(-2.34m, Dinheiro.De(-2.345m).Valor);
    }
}
