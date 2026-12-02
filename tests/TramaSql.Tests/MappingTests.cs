using System.Data;
using System.Diagnostics;
using System.Reflection;
using Microsoft.Data.Sqlite;

namespace TramaSql.Tests;

public sealed class MappingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Query_ClassesDeArmazenamentoVariaveis_PreservaLimitesTextoENulos(bool estrito)
    {
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        var sql = Sql.Text("""
            WITH dados(ordem, numero, medida, rotulo) AS (VALUES
                (1, -9223372036854775808, -0.125, 'ação 東京'),
                (2, '9223372036854775807', '2.5', NULL),
                (3, 0, 0, 42))
            SELECT numero, medida, rotulo FROM dados ORDER BY ordem
            """);
        var rows = session.Query<LeituraSensor>(sql, new QueryOptions { StrictMapping = estrito });
        Assert.Equal([long.MinValue, long.MaxValue, 0L], rows.Select(row => row.Numero));
        Assert.Equal([-0.125, 2.5, 0.0], rows.Select(row => row.Medida));
        Assert.Equal(["ação 東京", estrito ? null : "pendente", "42"], rows.Select(row => row.Rotulo));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Query_SqliteComTipoVariavelEntreConsultas_ReutilizaPlanoEConverteValor(bool estrito)
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT 7 AS codigo";
        using var first = command.ExecuteReader();
        var map = RowMapper<RegistroComCodigo>.For(first, estrito);
        Assert.True(first.Read());
        Assert.Equal(7L, map(first).Id);
        first.Close();

        command.CommandText = "SELECT '19' AS codigo UNION ALL SELECT 'invalido'";
        using var second = command.ExecuteReader();
        Assert.Same(map, RowMapper<RegistroComCodigo>.For(second, estrito));
        Assert.True(second.Read());
        Assert.Equal(19L, map(second).Id);
        Assert.True(second.Read());
        Assert.Contains("expected Int64", Assert.Throws<TramaSqlException>(() => map(second)).Message);
    }

    [Fact]
    public void Read_DbNullComDestinoObject_RespeitaNulabilidadeAntesDoTipoExato()
    {
        using var table = new DataTable();
        table.Columns.Add("Detalhe", typeof(object));
        table.Rows.Add(DBNull.Value);
        using var reader = table.CreateDataReader();
        Assert.True(reader.Read());

        Assert.Null(DataValue.Read<object?>(reader, 0, "Detalhe", required: false));
        var error = Assert.Throws<TramaSqlException>(() => DataValue.Read<object>(reader, 0, "Detalhe", required: true));
        Assert.Contains("member 'Detalhe', expected Object", error.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" WHERE 0=1")]
    public void Query_StructImutavelSemArgumentoObrigatorio_IdentificaColunaAusente(string filtro)
    {
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        var erro = Assert.Throws<TramaSqlException>(() => session.Query<KeyValuePair<long, string>>(
            Sql.Text("SELECT 'Ana' AS Value" + filtro), new QueryOptions { StrictMapping = true }));
        Assert.Contains("Key", erro.Message);
    }


    [Fact]
    public void Query_StructMutavelSemConstrutorCompativel_PreenchePropriedades()
    {
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        var item = session.QuerySingle<QuantidadeProjetada>(Sql.Text("SELECT 42 AS Quantidade"),
            new QueryOptions { StrictMapping = true });
        Assert.Equal(42, item.Quantidade);
    }

    [Fact]
    public void LazyLoadForObjects_ColunasComESemNulos_LeCadaValorUmaVez()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1 AS codigo, NULL AS Nota UNION ALL SELECT 2, 'entregue'";
        using var reader = command.ExecuteReader();
        var proxy = DispatchProxy.Create<IDataReader, CountingReaderProxy>();
        var counter = (CountingReaderProxy)proxy;
        counter.Reader = reader;

        IEnumerable<IDataReader> Rows()
        {
            while (reader.Read()) yield return proxy;
        }

        var rows = TramaSqlCommand.LazyLoadForObjects<PedidoComNota>(Rows()).ToList();
        Assert.Equal(["pendente", "entregue"], rows.Select(row => row.Nota));
        Assert.Equal(4, counter.ValueReads);
        Assert.Equal(0, counter.NullProbes);
    }

    [Fact]
    public void Query_TiposVariaveisNaMesmaColuna_ConverteCadaValorEPreservaInicializador()
    {
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        var sql = Sql.Text("""
            WITH pedidos(id, valor) AS (VALUES (1, 7), (2, NULL), (3, '1.25'), (4, 0))
            SELECT id AS codigo, valor AS Total, valor AS Nota FROM pedidos ORDER BY id
            """);

        var rows = session.Query<PedidoProjetado>(sql);
        Assert.Equal([7m, 0m, 1.25m, 0m], rows.Select(row => row.Total));
        Assert.Equal(["7", null, "1.25", "0"], rows.Select(row => row.Nota));
    }

    [Fact]
    public void Query_PropriedadeAposConstrutor_RespeitaNuloEConverteValor()
    {
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        var sql = Sql.Text("""
            WITH pedidos(Id, Ajuste) AS (VALUES (1, NULL), (2, '2.75'))
            SELECT Id, Ajuste FROM pedidos ORDER BY Id
            """);

        var rows = session.Query<PedidoComAjuste>(sql);
        Assert.Equal([1L, 2L], rows.Select(row => row.Id));
        Assert.Equal([3.50m, 2.75m], rows.Select(row => row.Ajuste));
    }

    [Fact]
    public void Query_ConversaoInvalidaNoModoCompativel_IdentificaColunaMembroETipo()
    {
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        var error = Assert.Throws<TramaSqlException>(() => session.Query<PedidoProjetado>(
            Sql.Text("SELECT 'inválido' AS codigo"), new QueryOptions { OperationName = "LerPedido" }));
        Assert.Contains("Column 'codigo' at ordinal 0, member 'Id', expected Int64", error.Message);
        Assert.Equal("LerPedido", error.Data["TramaSql.Operation"]);
    }

    [Fact]
    public void Query_SetterHerdadoENulo_RespeitaAliasEInicializadorEmCadaModo()
    {
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        var sql = Sql.Text("SELECT 17 AS codigo, NULL AS Nota");

        var compatible = session.QuerySingle<PedidoComNota>(sql);
        Assert.Equal(17, compatible.Id);
        Assert.Equal("pendente", compatible.Nota);

        var strict = session.QuerySingle<PedidoComNota>(sql, new QueryOptions { StrictMapping = true });
        Assert.Equal(17, strict.Id);
        Assert.Null(strict.Nota);
    }

    [Fact]
    public void Query_MembroObrigatorioAnulavelAusente_IdentificaMembroMesmoSemLinhas()
    {
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        var sql = Sql.Text("SELECT 17 AS codigo WHERE 1=0");
        var error = Assert.Throws<TramaSqlException>(() =>
            session.Query<PedidoComNota>(sql, new QueryOptions { StrictMapping = true }));
        Assert.Contains("PedidoComNota.Nota", error.Message);
    }

    [Theory]
    [InlineData("SELECT 3 AS codigo, NULL AS Total")]
    [InlineData("SELECT 3 AS codigo, 'ilegível' AS Total")]
    public void Query_ValorIncompativelNoSetterEstrito_InformaColunaOrdinalETipo(string sql)
    {
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        var error = Assert.Throws<TramaSqlException>(() => session.Query<PedidoProjetado>(
            Sql.Text(sql), new QueryOptions { StrictMapping = true, OperationName = "LerTotal" }));
        Assert.Contains("Total", error.Message);
        Assert.Contains("ordinal 1", error.Message);
        Assert.Contains("Decimal", error.Message);
        Assert.Equal("LerTotal", error.Data["TramaSql.Operation"]);
    }

    [Fact]
    public void Query_StructComConstrutorParametrizado_MapeiaArgumentosReordenados()
    {
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        var sql = Sql.Text("SELECT 'Ana' AS Value, 17 AS Key");
        var value = session.QuerySingle<KeyValuePair<long, string>>(sql, new QueryOptions { StrictMapping = true });
        Assert.Equal(new KeyValuePair<long, string>(17, "Ana"), value);
    }

    [Fact]
    public void Query_ColunaMonetariaAusente_DistingueProjecaoParcialDeEstrita()
    {
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        var partial = Sql.Text("SELECT 5 AS codigo");
        var result = session.QuerySingle<PedidoProjetado>(partial);
        Assert.Equal(5, result.Id);
        Assert.Equal(0m, result.Total);
        var strict = new QueryOptions { StrictMapping = true };
        var error = Assert.Throws<TramaSqlException>(() => session.QuerySingle<PedidoProjetado>(partial, strict));
        Assert.Contains(nameof(PedidoProjetado.Total), error.Message);
        var complete = session.QuerySingle<PedidoProjetado>(Sql.Text("SELECT 5 AS codigo, 0 AS Total"), strict);
        Assert.Null(complete.Nota);
        Assert.Equal("local", complete.Origem);
    }

    [Fact]
    public void Query_TiposTemporaisEnumeracaoEGuid_ConverteComCulturaInvariante()
    {
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        Assert.Equal(DateOnly.FromDateTime(new DateTime(2026, 11, 30)), session.QuerySingle<DateOnly>("SELECT '2026-11-30'"));
        Assert.Equal(new TimeOnly(14, 37), session.QuerySingle<TimeOnly>("SELECT '14:37:00'"));
        var instant = session.QuerySingle<DateTimeOffset>("SELECT '2026-11-30T14:37:00-03:00'");
        Assert.Equal(TimeSpan.FromHours(-3), instant.Offset);
        Assert.Equal(DayOfWeek.Monday, session.QuerySingle<DayOfWeek>("SELECT 'Monday'"));
        var id = Guid.NewGuid();
        Assert.Equal(id, session.QuerySingle<Guid>(Sql.Interpolated($"SELECT {id.ToString()}")));
    }

    [Fact]
    public void Query_ParametroEmDicionario_ResolvePeloNome()
    {
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        var values = new Dictionary<string, object?> { ["entrada"] = 21 };
        Assert.Equal(42, session.QuerySingle<int>(Sql.Text("SELECT 2 * @entrada", values)));
    }

    [Fact]
    public void Query_ProjecaoInvalida_EmiteOperacaoSemValores()
    {
        const string operation = "TesteDiagnosticoDeProjecao";
        Activity? stopped = null;
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == TramaSqlDiagnostics.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity => { if (activity.OperationName == operation) stopped = activity; }
        };
        ActivitySource.AddActivityListener(listener);
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"));
        var sql = Sql.Interpolated($"SELECT {"valor de teste"} AS codigo");
        Assert.Throws<TramaSqlException>(() => session.QuerySingle<PedidoProjetado>(sql,
            new QueryOptions { StrictMapping = true, OperationName = operation }));
        Assert.NotNull(stopped);
        Assert.Equal(ActivityStatusCode.Error, stopped.Status);
        Assert.DoesNotContain(stopped.Tags, tag => (tag.Value ?? "").Contains("valor de teste", StringComparison.Ordinal));
    }
}
