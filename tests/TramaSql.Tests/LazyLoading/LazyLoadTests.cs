using System.Data;
using Microsoft.Data.Sqlite;

namespace TramaSql.Tests;

public sealed class LazyLoadTests
{
    [Fact]
    public void LazyLoad_SequenciaNaoEnumerada_NaoAbreConexao()
    {
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        using var command = session.CreateTramaSqlCommand();

        var rows = command.LazyLoad(TramaSqlCommandType.Text, "SELECT 1");

        Assert.NotNull(rows);
        Assert.Equal(ConnectionState.Closed, session.State);
    }

    [Fact]
    public void LazyLoad_EnumeracaoCompletaComConexaoFechada_FechaConexaoAoTerminar()
    {
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        using var command = session.CreateTramaSqlCommand();
        var estados = new List<ConnectionState>();
        var valores = new List<long>();

        foreach (var row in command.LazyLoad(TramaSqlCommandType.Text, "SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3"))
        {
            estados.Add(session.State);
            valores.Add(row.GetInt64(0));
        }

        Assert.Equal([1L, 2L, 3L], valores);
        Assert.All(estados, estado => Assert.Equal(ConnectionState.Open, estado));
        Assert.Equal(ConnectionState.Closed, session.State);
    }

    [Fact]
    public void LazyLoad_ParadaAntecipadaComConexaoFechada_FechaConexaoNoDescarteDoIterador()
    {
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        using var command = session.CreateTramaSqlCommand();

        var primeiro = command.LazyLoadForObjects<int>(TramaSqlCommandType.Text, "SELECT 5 UNION ALL SELECT 6").First();

        Assert.Equal(5, primeiro);
        Assert.Equal(ConnectionState.Closed, session.State);
    }

    [Fact]
    public void LazyLoadForObjects_TipadoComParametrosAnonimosELegados_MapeiaCadaLinha()
    {
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        using var command = session.CreateTramaSqlCommand();
        const string sql = "SELECT @nome AS Nome UNION ALL SELECT upper(@nome)";

        var anonimos = command.LazyLoadForObjects<Contato>(TramaSqlCommandType.Text, sql, new { nome = "ana" }).ToList();
        var legados = command.LazyLoadForObjects<Contato>(TramaSqlCommandType.Text, sql, [new TramaSqlParameter("nome", "bia")]).ToList();

        Assert.Equal(["ana", "ANA"], anonimos.Select(contato => contato.Nome));
        Assert.Equal(["bia", "BIA"], legados.Select(contato => contato.Nome));
    }

    [Fact]
    public void LazyLoadForObjects_Dinamico_ExpoeColunasEConverteNuloParaNull()
    {
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        using var command = session.CreateTramaSqlCommand();

        var rows = command.LazyLoadForObjects(TramaSqlCommandType.Text,
            "SELECT 1 AS Id, 'aberto' AS Nota UNION ALL SELECT 2, NULL", (object?)null).ToList();

        Assert.Equal(2, rows.Count);
        var primeiro = (IDictionary<string, object?>)rows[0];
        var segundo = (IDictionary<string, object?>)rows[1];
        Assert.Equal(1L, primeiro["Id"]);
        Assert.Equal("aberto", primeiro["Nota"]);
        Assert.Equal(2L, segundo["Id"]);
        Assert.Null(segundo["Nota"]);
    }

    [Fact]
    public void LazyLoadForObjects_LinhaNulaNaSequenciaExterna_IgnoraEntrada()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT 'Ana' AS Nome UNION ALL SELECT 'Bia'";
        using var reader = command.ExecuteReader();

        IEnumerable<IDataReader> Rows()
        {
            yield return null!;
            while (reader.Read())
            {
                yield return reader;
                yield return null!;
            }
        }

        var contatos = TramaSqlCommand.LazyLoadForObjects<Contato>(Rows()).ToList();

        Assert.Equal(["Ana", "Bia"], contatos.Select(contato => contato.Nome));
    }

    [Fact]
    public void LazyLoadForObjects_DinamicoComLinhaNulaNaSequenciaExterna_IgnoraEntrada()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT 10 AS Valor";
        using var reader = command.ExecuteReader();

        IEnumerable<IDataReader> Rows()
        {
            yield return null!;
            while (reader.Read()) yield return reader;
        }

        var rows = TramaSqlCommand.LazyLoadForObjects(Rows()).ToList();

        var unico = (IDictionary<string, object?>)Assert.Single(rows);
        Assert.Equal(10L, unico["Valor"]);
    }

    [Fact]
    public void LazyLoadForObjects_EnumAnulavel_MapeiaNumeroENulo()
    {
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        using var command = session.CreateTramaSqlCommand();

        var situacoes = command.LazyLoadForObjects<SituacaoPedido?>(TramaSqlCommandType.Text,
            "SELECT 2 UNION ALL SELECT NULL UNION ALL SELECT 3", (object?)null).ToList();

        Assert.Equal([SituacaoPedido.Faturado, null, SituacaoPedido.Cancelado], situacoes);
    }

    [Fact]
    public void LazyLoad_ComandoDescartado_LancaObjectDisposedException()
    {
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        var command = session.CreateTramaSqlCommand();
        command.Dispose();

        Assert.Throws<ObjectDisposedException>(() => command.LazyLoad(TramaSqlCommandType.Text, "SELECT 1").ToList());
        Assert.Equal(ConnectionState.Closed, session.State);
    }
}
