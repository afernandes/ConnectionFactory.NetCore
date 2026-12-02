using System.Data;
using DuckDB.NET.Data;

namespace TramaSql.Tests;

public sealed class ProviderParityTests
{
    public static IEnumerable<object[]> Providers()
    {
        yield return ["DuckDB"];
#if SQLCE
        if (System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.X64)
            yield return ["Compact"];
#endif
        foreach (var name in new[] { "Oracle", "OracleXE", "Firebird" })
            if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TRAMASQL_TEST_" + name.ToUpperInvariant())))
                yield return [name];
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public async Task Query_ParametrosEmOrdemInversa_PreservaValoresNaFachadaENaSessao(string provider)
    {
        await using var db = await ProviderDatabase.OpenAsync(provider);
        await db.Session.ExecuteAsync($"INSERT INTO {db.Table}(id, nome) VALUES (1, 'a')");
        var prefix = db.Session.Dialect.ParameterPrefix;
        var sql = $"SELECT CAST({prefix}b AS INTEGER) * 10 + CAST({prefix}a AS INTEGER) FROM {db.Table}";
        var args = new { a = 2, b = 7 };
        using var command = db.Session.CreateTramaSqlCommand();
        Assert.Equal(72, command.QueryFirst<int>(sql, args));
        Assert.Equal(72, await db.Session.QuerySingleAsync<int>(Sql.Text(sql, args)));
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public async Task Query_ListaVaziaComColunaDeTextoNula_PreservaInENotIn(string provider)
    {
        await using var db = await ProviderDatabase.OpenAsync(provider);
        await db.Session.ExecuteAsync($"INSERT INTO {db.Table}(id, nome) VALUES (1, NULL)");
        await db.Session.ExecuteAsync($"INSERT INTO {db.Table}(id, nome) VALUES (2, 'b')");
        var table = Sql.Text(db.Table);
        var empty = Sql.List(Array.Empty<string>());
        Assert.Empty(await db.Session.QueryAsync<int>(Sql.Interpolated($"SELECT id FROM {table} WHERE nome IN {empty}")));
        Assert.Equal(new[] { 1, 2 }, db.Session.Query<int>(
            Sql.Interpolated($"SELECT id FROM {table} WHERE nome NOT IN {empty} ORDER BY id")));
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public async Task BeginTransaction_DescarteRollbackECommit_ReutilizaUmaSessao(string provider)
    {
        await using var db = await ProviderDatabase.OpenAsync(provider);
        var session = db.Session;
        using (var transaction = session.BeginTransaction())
        {
            Assert.Same(transaction, session.Transaction);
            Assert.Throws<InvalidOperationException>(() => session.BeginTransaction());
            session.Execute($"INSERT INTO {db.Table}(id) VALUES (1)");
        }
        Assert.Null(session.Transaction);
        await using (var transaction = await session.BeginTransactionAsync())
        {
            await session.ExecuteAsync($"INSERT INTO {db.Table}(id) VALUES (2)");
            await transaction.RollbackAsync();
        }
        using (var transaction = session.BeginTransaction())
        {
            session.Execute($"INSERT INTO {db.Table}(id) VALUES (3)");
            transaction.Commit();
        }
        Assert.Equal(new[] { 3 }, await session.QueryAsync<int>($"SELECT id FROM {db.Table}"));
    }

    [Fact]
    public void BeginTransaction_DuckDbComIsolamentoExplicito_RespeitaEscolhaDoChamador()
    {
        using var session = new TramaSqlConnection(new DuckDBConnection("Data Source=:memory:"));
        Assert.Throws<ArgumentException>(() => session.BeginTransaction(IsolationLevel.ReadCommitted));
        using var transaction = session.BeginTransaction(IsolationLevel.Snapshot);
        Assert.Equal(IsolationLevel.Snapshot, transaction.IsolationLevel);
    }

    [Fact]
    public void TramaSqlConnection_DialetoExplicito_PreservaInstanciaDoConsumidor()
    {
        var dialect = new ParameterOnlyDialect();
        using var session = new TramaSqlConnection(new DuckDBConnection("Data Source=:memory:"), dialect);
        Assert.Same(dialect, session.Dialect);
    }
}
