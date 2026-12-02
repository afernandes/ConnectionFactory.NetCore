using System.Data;
using System.Dynamic;
using Microsoft.Data.Sqlite;

namespace TramaSql.Tests;

public sealed class LegacyContractTests
{
    [Fact]
    public void LazyLoadForObjects_MesmoLeitorComEsquemaReordenado_UsaOrdinaisDoConjuntoAtual()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "SELECT 10 AS Key, 70 AS Value; SELECT 80 AS Value, 20 AS Key";
        using var reader = command.ExecuteReader();
        var items = TramaSqlCommand.LazyLoadForObjects<KeyValuePair<long, long>>(Rows(reader)).ToArray();
        Assert.Equal([new(10L, 70L), new(20L, 80L)], items);

        static IEnumerable<IDataReader> Rows(IDataReader reader)
        {
            do
            {
                while (reader.Read()) yield return reader;
            } while (reader.NextResult());
        }
    }


    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExecuteReader_ComandoDescartado_MantemConexaoFechada(bool assincrono)
    {
        await using var db = new SqliteConnection("Data Source=:memory:");
        await using var session = new TramaSqlConnection(db, null, leaveOpen: true);
        var command = session.CreateTramaSqlCommand();
        command.Dispose();
        if (assincrono)
            await Assert.ThrowsAsync<ObjectDisposedException>(() => command.ExecuteReaderAsync(TramaSqlCommandType.Text, "SELECT 1"));
        else
            Assert.Throws<ObjectDisposedException>(() => command.ExecuteReader(TramaSqlCommandType.Text, "SELECT 1"));
        Assert.Equal(ConnectionState.Closed, db.State);
    }

    [Fact]
    public void Query_EscalarInteiro_LePrimeiraColuna()
    {
        using var session = Open();
        Assert.Equal(42, session.Query<int>("SELECT 42").Single());
        using var command = session.CreateTramaSqlCommand();
        Assert.Equal(42, command.ExecuteScalar<int>(TramaSqlCommandType.Text, "SELECT 42"));
    }

    [Fact]
    public void Query_TransacaoEncerrada_ReutilizaConexao()
    {
        using var session = Open();
        using (var tx = session.BeginTransaction(IsolationLevel.Serializable))
        {
            tx.Commit();
        }

        Assert.Equal(7, session.Query<int>("SELECT 7").Single());
    }

    [Fact]
    public void QueryForList_ConexaoEmprestada_PreservaEstado()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        connection.QueryForList<int>("SELECT 7", new { });
        Assert.Equal(ConnectionState.Open, connection.State);
    }

    [Fact]
    public async Task QueryFirstInterpolated_ArgumentoNasDuasFachadas_UsaMesmoBinding()
    {
        using var session = Open();
        using var command = session.CreateTramaSqlCommand();
        string nome = "D'Ávila";
        Assert.Equal(nome, (await command.QueryFirstInterpolatedAsync<Contato>($"SELECT {nome} AS Nome"))?.Nome);
        Assert.Equal(nome, session.QueryFirstInterpolated<Contato>($"SELECT {nome} AS Nome")?.Nome);
    }

    [Fact]
    public void QueryFirst_ResultadoVazio_LancaExcecao()
    {
        using var session = Open();
        Assert.Throws<InvalidOperationException>(() => session.QueryFirst<Contato>("SELECT 1 WHERE 1=0"));
    }

    [Fact]
    public void Query_ParametrosIteradosAceitos_LeValor()
    {
        using var session = Open();
        var parameters = Enumerable.Repeat("Nome", 1).Select(key => new TramaSqlParameter(key, "Ana"));
        Assert.Equal("Ana", session.Query<Contato>("SELECT @Nome AS Nome", parameters).Single().Nome);
    }

    [Fact]
    public void Query_ObjetoAnonimoEExpando_VinculaPropriedades()
    {
        using var session = Open();
        dynamic parameters = new ExpandoObject();
        parameters.Nome = "Ana";
        Assert.Equal("Ana", session.QueryFirst<Contato>("SELECT @Nome AS Nome", (object)parameters).Nome);
        Assert.Equal("Bia", session.QueryFirst<Contato>("SELECT @Nome AS Nome", new { Nome = "Bia" }).Nome);
    }

    private static TramaSqlConnection Open() => new(new SqliteConnection("Data Source=:memory:"), SqliteDialect.Instance);
}
