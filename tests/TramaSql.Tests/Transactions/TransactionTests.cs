using System.Data;
using Microsoft.Data.Sqlite;

namespace TramaSql.Tests;

public sealed class TransactionTests
{
    [Fact]
    public void CreateTransaction_Commit_PersisteAlteracoes()
    {
        using var session = OpenWithTable();
        using (var tx = session.CreateTransaction())
        {
            session.Execute("INSERT INTO pedido (id) VALUES (1)");
            tx.Commit();
        }

        Assert.Equal(new[] { 1 }, session.Query<int>("SELECT id FROM pedido"));
        Assert.Null(session.Transaction);
    }

    [Fact]
    public void CreateTransaction_DescarteSemCommit_DesfazAlteracoes()
    {
        using var session = OpenWithTable();
        using (session.CreateTransaction())
        {
            session.Execute("INSERT INTO pedido (id) VALUES (1)");
            Assert.Equal(1, session.QuerySingle<int>("SELECT COUNT(*) FROM pedido"));
        }

        Assert.Equal(0, session.QuerySingle<int>("SELECT COUNT(*) FROM pedido"));
        Assert.Null(session.Transaction);
    }

    [Fact]
    public void BeginTransaction_TransacaoAtiva_LancaInvalidOperationException()
    {
        using var session = OpenWithTable();
        using var tx = session.BeginTransaction();

        Assert.Throws<InvalidOperationException>(() => session.BeginTransaction());
        Assert.Throws<InvalidOperationException>(() => session.CreateTransaction());
        Assert.Same(tx, session.Transaction);
    }

    [Fact]
    public async Task BeginTransactionAsync_TransacaoAtiva_LancaInvalidOperationException()
    {
        await using var session = OpenWithTable();
        await using var tx = await session.BeginTransactionAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => session.BeginTransactionAsync());
        Assert.Same(tx, session.Transaction);
    }

    [Fact]
    public void BeginTransaction_AposRollback_PermiteNovaTransacaoNaMesmaSessao()
    {
        using var session = OpenWithTable();
        using (var first = session.BeginTransaction())
        {
            session.Execute("INSERT INTO pedido (id) VALUES (1)");
            first.Rollback();
        }

        Assert.Null(session.Transaction);
        using (var second = session.BeginTransaction(IsolationLevel.Serializable))
        {
            session.Execute("INSERT INTO pedido (id) VALUES (2)");
            second.Commit();
        }

        Assert.Equal(new[] { 2 }, session.Query<int>("SELECT id FROM pedido"));
    }

    [Fact]
    public void BeginTransaction_ComandoLegado_ParticipaDaTransacaoDaSessao()
    {
        using var session = OpenWithTable();
        using var command = session.CreateTramaSqlCommand();
        using (var tx = session.BeginTransaction())
        {
            Assert.Equal(1, command.ExecuteNonQuery(TramaSqlCommandType.Text, "INSERT INTO pedido (id) VALUES (@id)", new { id = 7 }));
            Assert.Equal(7, command.ExecuteScalar<int>(TramaSqlCommandType.Text, "SELECT id FROM pedido"));
            tx.Rollback();
        }

        Assert.Equal(0, command.ExecuteScalar<int>(TramaSqlCommandType.Text, "SELECT COUNT(*) FROM pedido"));
    }

    [Fact]
    public void Dispose_TransacaoPendenteEmConexaoEmprestada_DesfazAlteracoesEMantemConexaoAberta()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using (var setup = new TramaSqlConnection(connection, null, leaveOpen: true))
            setup.Execute("CREATE TABLE pedido (id integer NOT NULL)");

        using (var session = new TramaSqlConnection(connection, null, leaveOpen: true))
        {
            session.BeginTransaction();
            session.Execute("INSERT INTO pedido (id) VALUES (1)");
        }

        Assert.Equal(ConnectionState.Open, connection.State);
        using var verify = new TramaSqlConnection(connection, null, leaveOpen: true);
        Assert.Equal(0, verify.QuerySingle<int>("SELECT COUNT(*) FROM pedido"));
    }

    [Fact]
    public void FromTransaction_TransacaoExternaEncerrada_LancaInvalidOperationException()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var tx = connection.BeginTransaction();
        using var session = TramaSqlConnection.FromTransaction(connection, tx);
        Assert.Equal(1, session.QuerySingle<int>("SELECT 1"));

        tx.Commit();

        var error = Assert.Throws<InvalidOperationException>(() => session.QuerySingle<int>("SELECT 1"));
        Assert.Contains("external transaction", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void FromTransaction_DescarteDaSessao_PreservaTransacaoEConexaoDoChamador()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using (var setup = new TramaSqlConnection(connection, null, leaveOpen: true))
            setup.Execute("CREATE TABLE pedido (id integer NOT NULL)");
        using var tx = connection.BeginTransaction();

        using (var session = TramaSqlConnection.FromTransaction(connection, tx))
        {
            session.Execute("INSERT INTO pedido (id) VALUES (3)");
            Assert.Throws<InvalidOperationException>(() => session.BeginTransaction());
        }

        Assert.Equal(ConnectionState.Open, connection.State);
        Assert.Same(connection, tx.Connection);
        tx.Commit();
        using var verify = new TramaSqlConnection(connection, null, leaveOpen: true);
        Assert.Equal(3, verify.QuerySingle<int>("SELECT id FROM pedido"));
    }

    [Fact]
    public void FromTransaction_TransacaoNula_LancaArgumentNullException()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        Assert.Throws<ArgumentNullException>(() => TramaSqlConnection.FromTransaction(connection, null!));
    }

    private static TramaSqlConnection OpenWithTable()
    {
        var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        session.Open();
        session.Execute("CREATE TABLE pedido (id integer NOT NULL)");
        return session;
    }
}
