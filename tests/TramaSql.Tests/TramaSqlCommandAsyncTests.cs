using System.Data;
using System.Data.Common;
using Microsoft.Data.Sqlite;

namespace TramaSql.Tests;

public sealed class TramaSqlCommandAsyncTests
{
    [Fact]
    public async Task ExecuteNonQueryAsync_InsercaoComParametros_RetornaLinhasAfetadas()
    {
        await using var session = await OpenAsync();
        using var command = session.CreateTramaSqlCommand();

        int afetadas = await command.ExecuteNonQueryAsync(TramaSqlCommandType.Text,
            "INSERT INTO contatos (id, nome) VALUES (@id, @nome)", new { id = 3, nome = "Caio" }, CancellationToken.None);

        Assert.Equal(1, afetadas);
        Assert.Equal(3L, await command.ExecuteScalarAsync<long>(TramaSqlCommandType.Text, "SELECT COUNT(*) FROM contatos", CancellationToken.None));
    }

    [Fact]
    public async Task ExecuteScalarAsync_ConsultaComParametro_RetornaValorConvertido()
    {
        await using var session = await OpenAsync();
        using var command = session.CreateTramaSqlCommand();

        string? nome = await command.ExecuteScalarAsync<string>(TramaSqlCommandType.Text,
            "SELECT nome FROM contatos WHERE id = @id", new { id = 2 }, CancellationToken.None);
        int total = await command.ExecuteScalarAsync<int>(TramaSqlCommandType.Text, "SELECT COUNT(*) FROM contatos", CancellationToken.None);

        Assert.Equal("Bia", nome);
        Assert.Equal(2, total);
    }

    [Fact]
    public async Task ExecuteReaderAsync_ConsultaOrdenada_LeLinhasEmOrdem()
    {
        await using var session = await OpenAsync();
        using var command = session.CreateTramaSqlCommand();
        var nomes = new List<string>();

        await using (DbDataReader reader = await command.ExecuteReaderAsync(TramaSqlCommandType.Text,
            "SELECT nome FROM contatos WHERE id >= @minimo ORDER BY id", new { minimo = 1 }, CancellationToken.None))
        {
            while (await reader.ReadAsync())
                nomes.Add(reader.GetString(0));
        }

        Assert.Equal(["Ana", "Bia"], nomes);
    }

    [Fact]
    public async Task QueryForObjectAsync_RegistroExistente_MapeiaObjeto()
    {
        await using var session = await OpenAsync();
        using var command = session.CreateTramaSqlCommand();

        Contato? contato = await command.QueryForObjectAsync<Contato>(
            "SELECT nome AS Nome FROM contatos WHERE id = @id", new { id = 1 }, CancellationToken.None);

        Assert.Equal("Ana", contato?.Nome);
    }

    [Fact]
    public async Task QueryForObjectAsync_SemRegistros_RetornaPadrao()
    {
        await using var session = await OpenAsync();
        using var command = session.CreateTramaSqlCommand();

        Contato? contato = await command.QueryForObjectAsync<Contato>(
            "SELECT nome AS Nome FROM contatos WHERE id = @id", new { id = 99 }, CancellationToken.None);

        Assert.Null(contato);
    }

    [Fact]
    public async Task QueryForListAsync_ConsultaComParametros_MapeiaTodosOsObjetos()
    {
        await using var session = await OpenAsync();
        using var command = session.CreateTramaSqlCommand();

        IList<Contato> contatos = await command.QueryForListAsync<Contato>(TramaSqlCommandType.Text,
            "SELECT nome AS Nome FROM contatos WHERE id <= @maximo ORDER BY id", new { maximo = 2 }, CancellationToken.None);

        Assert.Equal(["Ana", "Bia"], contatos.Select(contato => contato.Nome));
    }

    [Theory]
    [InlineData(nameof(TramaSqlCommand.ExecuteNonQueryAsync))]
    [InlineData(nameof(TramaSqlCommand.ExecuteScalarAsync))]
    [InlineData(nameof(TramaSqlCommand.ExecuteReaderAsync))]
    [InlineData(nameof(TramaSqlCommand.QueryForObjectAsync))]
    [InlineData(nameof(TramaSqlCommand.QueryForListAsync))]
    public async Task OperacaoAsync_TokenPreCancelado_LancaCancelamentoSemAlterarDados(string operacao)
    {
        await using var session = await OpenAsync();
        using var command = session.CreateTramaSqlCommand();
        var cancelado = new CancellationToken(true);
        const string insercao = "INSERT INTO contatos (id, nome) VALUES (9, 'Zeca')";

        Func<Task> executar = operacao switch
        {
            nameof(TramaSqlCommand.ExecuteNonQueryAsync) => () => command.ExecuteNonQueryAsync(TramaSqlCommandType.Text, insercao, cancelado),
            nameof(TramaSqlCommand.ExecuteScalarAsync) => () => command.ExecuteScalarAsync<int>(TramaSqlCommandType.Text, insercao, cancelado),
            nameof(TramaSqlCommand.ExecuteReaderAsync) => () => command.ExecuteReaderAsync(TramaSqlCommandType.Text, insercao, cancelado),
            nameof(TramaSqlCommand.QueryForObjectAsync) => () => command.QueryForObjectAsync<int>(insercao, cancelado),
            nameof(TramaSqlCommand.QueryForListAsync) => () => command.QueryForListAsync<int>(insercao, cancelado),
            _ => throw new ArgumentOutOfRangeException(nameof(operacao), operacao, null)
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(executar);
        Assert.Equal(2L, await command.ExecuteScalarAsync<long>(TramaSqlCommandType.Text, "SELECT COUNT(*) FROM contatos", CancellationToken.None));
    }

    [Fact]
    public async Task CreateTransactionAsync_CommitAsync_PersisteAlteracoes()
    {
        await using var session = await OpenAsync();
        using var command = session.CreateTramaSqlCommand();

        await using (TramaSqlTransaction transacao = await session.CreateTransactionAsync(IsolationLevel.Serializable, CancellationToken.None))
        {
            await command.ExecuteNonQueryAsync(TramaSqlCommandType.Text, "INSERT INTO contatos (id, nome) VALUES (3, 'Caio')", CancellationToken.None);
            Assert.NotNull(session.Transaction);
            await transacao.CommitAsync(CancellationToken.None);
        }

        Assert.Null(session.Transaction);
        Assert.Equal(3L, await command.ExecuteScalarAsync<long>(TramaSqlCommandType.Text, "SELECT COUNT(*) FROM contatos", CancellationToken.None));
    }

    [Fact]
    public async Task CreateTransactionAsync_RollbackAsync_DesfazAlteracoes()
    {
        await using var session = await OpenAsync();
        using var command = session.CreateTramaSqlCommand();

        await using (TramaSqlTransaction transacao = await session.CreateTransactionAsync())
        {
            await command.ExecuteNonQueryAsync(TramaSqlCommandType.Text, "DELETE FROM contatos", CancellationToken.None);
            Assert.Equal(0L, await command.ExecuteScalarAsync<long>(TramaSqlCommandType.Text, "SELECT COUNT(*) FROM contatos", CancellationToken.None));
            await transacao.RollbackAsync(CancellationToken.None);
        }

        Assert.Equal(2L, await command.ExecuteScalarAsync<long>(TramaSqlCommandType.Text, "SELECT COUNT(*) FROM contatos", CancellationToken.None));
    }

    [Fact]
    public async Task CreateTransactionAsync_DescarteAssincronoSemCommit_DesfazAlteracoes()
    {
        await using var session = await OpenAsync();
        using var command = session.CreateTramaSqlCommand();

        await using (await session.CreateTransactionAsync())
            await command.ExecuteNonQueryAsync(TramaSqlCommandType.Text, "DELETE FROM contatos", CancellationToken.None);

        Assert.Equal(2L, await command.ExecuteScalarAsync<long>(TramaSqlCommandType.Text, "SELECT COUNT(*) FROM contatos", CancellationToken.None));
    }

    [Fact]
    public void Rollback_TransacaoDeCompatibilidade_DesfazAlteracoes()
    {
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"), SqliteDialect.Instance);
        session.Open();
        using var command = session.CreateTramaSqlCommand();
        command.ExecuteNonQuery(TramaSqlCommandType.Text, "CREATE TABLE contatos (id INTEGER NOT NULL)");

        using (TramaSqlTransaction transacao = session.CreateTransaction())
        {
            command.ExecuteNonQuery(TramaSqlCommandType.Text, "INSERT INTO contatos (id) VALUES (1)");
            transacao.Rollback();
        }

        Assert.Equal(0L, command.ExecuteScalar<long>(TramaSqlCommandType.Text, "SELECT COUNT(*) FROM contatos"));
    }

    [Fact]
    public async Task CreateTransactionAsync_TransacaoJaAtiva_LancaExcecao()
    {
        await using var session = await OpenAsync();

        await using (await session.CreateTransactionAsync())
            await Assert.ThrowsAsync<InvalidOperationException>(() => session.CreateTransactionAsync());

        await using (await session.CreateTransactionAsync())
            Assert.NotNull(session.Transaction);
    }

    [Fact]
    public async Task CreateTransactionAsync_TokenPreCancelado_NaoAbreConexaoNemTransacao()
    {
        await using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"), SqliteDialect.Instance);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            session.CreateTransactionAsync(IsolationLevel.Unspecified, new CancellationToken(true)));

        Assert.Equal(ConnectionState.Closed, session.State);
        Assert.Null(session.Transaction);
    }

    private static async Task<TramaSqlConnection> OpenAsync()
    {
        var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"), SqliteDialect.Instance);
        await session.OpenAsync();
        using var command = session.CreateTramaSqlCommand();
        await command.ExecuteNonQueryAsync(TramaSqlCommandType.Text,
            "CREATE TABLE contatos (id INTEGER NOT NULL PRIMARY KEY, nome TEXT NOT NULL); " +
            "INSERT INTO contatos (id, nome) VALUES (1, 'Ana'), (2, 'Bia')", CancellationToken.None);
        return session;
    }
}
