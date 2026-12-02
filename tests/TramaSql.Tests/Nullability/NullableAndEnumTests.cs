using Microsoft.Data.Sqlite;

namespace TramaSql.Tests;

public sealed class NullableAndEnumTests
{
    private static readonly QueryOptions Strict = new() { StrictMapping = true };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Query_EscalaresAnulaveisComNulos_PreservaNulosEValores(bool estrito)
    {
        using var session = Open();
        var options = new QueryOptions { StrictMapping = estrito };

        Assert.Equal([1, null, 3], session.Query<int?>("SELECT 1 UNION ALL SELECT NULL UNION ALL SELECT 3", options));
        Assert.Equal([null, 2.5m], session.Query<decimal?>("SELECT NULL UNION ALL SELECT '2.5'", options));
        Assert.Equal([null, true], session.Query<bool?>("SELECT NULL UNION ALL SELECT 1", options));
    }

    [Fact]
    public void QuerySingle_EscalarNaoAnulavelComNulo_RetornaPadraoNoModoCompativel()
    {
        using var session = Open();

        Assert.Equal(0, session.QuerySingle<int>("SELECT NULL"));
        Assert.Null(session.QuerySingle<string>("SELECT NULL"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Query_RecordComMembrosAnulaveis_MapeiaNulosEValores(bool estrito)
    {
        using var session = Open();
        var sql = Sql.Text("""
            SELECT 1 AS Id, NULL AS Volumes, NULL AS Frete, NULL AS PrevistaEm, NULL AS Observacao
            UNION ALL
            SELECT 2, 3, '15.90', '2026-12-10T09:00:00-03:00', 'portaria'
            """);

        var entregas = session.Query<EntregaAgendada>(sql, new QueryOptions { StrictMapping = estrito });

        Assert.Equal(new EntregaAgendada(1, null, null, null, null), entregas[0]);
        Assert.Equal(new EntregaAgendada(2, 3, 15.90m,
            new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.FromHours(-3)), "portaria"), entregas[1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Query_EnumGravadoComoNumeroOuTexto_MapeiaMembrosEnumEAnulavel(bool estrito)
    {
        using var session = Open();
        var sql = Sql.Text("""
            SELECT 1 AS Id, 1 AS Situacao, NULL AS SituacaoAnterior
            UNION ALL SELECT 2, 'Faturado', 1
            UNION ALL SELECT 3, 3, 'faturado'
            """);

        var pedidos = session.Query<PedidoSituacao>(sql, new QueryOptions { StrictMapping = estrito });

        Assert.Equal([SituacaoPedido.Aberto, SituacaoPedido.Faturado, SituacaoPedido.Cancelado], pedidos.Select(p => p.Situacao));
        Assert.Equal([null, SituacaoPedido.Aberto, SituacaoPedido.Faturado], pedidos.Select(p => p.SituacaoAnterior));
    }

    [Fact]
    public void Query_EnumComNuloEmMembroNaoAnulavel_LancaTramaSqlExceptionNoModoEstrito()
    {
        using var session = Open();
        var sql = Sql.Text("SELECT 1 AS Id, NULL AS Situacao, NULL AS SituacaoAnterior");

        Assert.Equal(default, session.QuerySingle<PedidoSituacao>(sql).Situacao);
        var error = Assert.Throws<TramaSqlException>(() => session.QuerySingle<PedidoSituacao>(sql, Strict));
        Assert.Contains(nameof(PedidoSituacao.Situacao), error.Message);
    }

    [Fact]
    public void Query_EnumComNomeDesconhecido_IdentificaColunaEMembro()
    {
        using var session = Open();
        var sql = Sql.Text("SELECT 1 AS Id, 'Devolvido' AS Situacao, NULL AS SituacaoAnterior");

        var error = Assert.Throws<TramaSqlException>(() => session.QuerySingle<PedidoSituacao>(sql));

        Assert.Contains("Column 'Situacao'", error.Message);
        Assert.Contains("member 'Situacao'", error.Message);
        Assert.IsType<ArgumentException>(error.InnerException);
    }

    [Fact]
    public void Execute_ParametrosEnumENulo_GravaValorSubjacenteEDbNull()
    {
        using var session = Open();
        session.Open();
        session.Execute("CREATE TABLE pedido (id integer NOT NULL, situacao integer NOT NULL, anterior integer NULL, nota text NULL)");

        session.Execute(Sql.Text("INSERT INTO pedido VALUES (@id, @situacao, @anterior, @nota)", new
        {
            id = 1,
            situacao = SituacaoPedido.Cancelado,
            anterior = (SituacaoPedido?)null,
            nota = (string?)null
        }));
        session.Execute(Sql.Text("INSERT INTO pedido VALUES (@id, @situacao, @anterior, @nota)", new
        {
            id = 2,
            situacao = SituacaoPedido.Aberto,
            anterior = (SituacaoPedido?)SituacaoPedido.Faturado,
            nota = "urgente"
        }));

        Assert.Equal(["integer|null|null", "integer|integer|text"], session.Query<string>(
            "SELECT typeof(situacao) || '|' || typeof(anterior) || '|' || typeof(nota) FROM pedido ORDER BY id"));
        Assert.Equal([3L, 1L], session.Query<long>("SELECT situacao FROM pedido ORDER BY id"));
        var pedidos = session.Query<PedidoSituacao>("SELECT id, situacao, anterior AS SituacaoAnterior FROM pedido ORDER BY id", Strict);
        Assert.Equal([null, SituacaoPedido.Faturado], pedidos.Select(p => p.SituacaoAnterior));
    }

    [Fact]
    public void Execute_ParametroEnumSemConversor_EntregaEnumNativoAoProvedor()
    {
        object? enviado = null;
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"))
        {
            Options = new SessionOptions { ConfigureCommand = command => enviado = command.Parameters[0].Value }
        };

        Assert.Equal(3L, session.QuerySingle<long>(Sql.Text("SELECT @situacao", new { situacao = SituacaoPedido.Cancelado })));

        Assert.Equal(SituacaoPedido.Cancelado, Assert.IsType<SituacaoPedido>(enviado));
    }

    [Fact]
    public void Execute_ParametroEnumComConversorDaSessao_PriorizaConversor()
    {
        object? enviado = null;
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"))
        {
            Options = new SessionOptions
            {
                Converters = TypeConverters.Empty.With(
                    valor => Enum.Parse<SituacaoPedido>((string)valor, ignoreCase: true),
                    situacao => situacao.ToString().ToLowerInvariant()),
                ConfigureCommand = command => enviado = command.Parameters[0].Value
            }
        };

        var lido = session.QuerySingle<SituacaoPedido>(Sql.Text("SELECT @situacao", new { situacao = SituacaoPedido.Faturado }));

        Assert.Equal("faturado", enviado);
        Assert.Equal(SituacaoPedido.Faturado, lido);
    }

    [Fact]
    public void Query_ParametroNuloEmFiltro_ComparaComIsNull()
    {
        using var session = Open();

        Assert.True(session.QuerySingle<bool>(Sql.Text("SELECT @nota IS NULL", new { nota = (string?)null })));
        Assert.True(session.QuerySingle<bool>(Sql.Text("SELECT @nota IS NULL", new[] { new TramaSqlParameter("nota", null) })));
        Assert.False(session.QuerySingle<bool>(Sql.Text("SELECT @nota IS NULL", new { nota = "" })));
    }

    [Fact]
    public void Query_InterpolacaoComEnumENulo_VinculaComoParametros()
    {
        using var session = Open();
        SituacaoPedido situacao = SituacaoPedido.Faturado;
        int? quantidade = null;

        var resultado = session.QuerySingle<string>(Sql.Interpolated(
            $"SELECT CAST({situacao} AS text) || '|' || coalesce({quantidade}, 'nulo')"));

        Assert.Equal("2|nulo", resultado);
    }

    [Fact]
    public void ExecuteScalar_EnumAnulavelComNulo_RetornaNull()
    {
        using var session = Open();
        using var command = session.CreateTramaSqlCommand();

        Assert.Null(command.ExecuteScalar<SituacaoPedido?>(TramaSqlCommandType.Text, "SELECT NULL"));
        Assert.Equal(SituacaoPedido.Cancelado, command.ExecuteScalar<SituacaoPedido?>(TramaSqlCommandType.Text, "SELECT 3"));
        Assert.Equal(SituacaoPedido.Aberto, command.ExecuteScalar<SituacaoPedido>(TramaSqlCommandType.Text, "SELECT 'aberto'"));
    }

    private static TramaSqlConnection Open() => new(new SqliteConnection("Data Source=:memory:"));
}
