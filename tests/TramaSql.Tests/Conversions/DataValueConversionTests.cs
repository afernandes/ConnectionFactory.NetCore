using System.Data;
using System.Globalization;

namespace TramaSql.Tests;

public sealed class DataValueConversionTests
{
    [Fact]
    public void ConvertTo_NuloOuDbNull_RetornaPadraoDoTipo()
    {
        Assert.Equal(0, DataValue.ConvertTo<int>(null));
        Assert.Equal(0, DataValue.ConvertTo<int>(DBNull.Value));
        Assert.Null(DataValue.ConvertTo<int?>(DBNull.Value));
        Assert.Null(DataValue.ConvertTo<string>(DBNull.Value));
        Assert.Null(DataValue.ConvertTo<SituacaoPedido?>(null));
        Assert.Equal(default, DataValue.ConvertTo<SituacaoPedido>(DBNull.Value));
    }

    [Fact]
    public void ConvertTo_ValorDoMesmoTipo_RetornaMesmaInstancia()
    {
        var bytes = new byte[] { 1, 2, 3 };
        Assert.Same(bytes, DataValue.ConvertTo<byte[]>(bytes));
        object boxed = 42;
        Assert.Same(boxed, DataValue.ConvertTo<object>(boxed));
    }

    [Theory]
    [InlineData("faturado", SituacaoPedido.Faturado)]
    [InlineData("CANCELADO", SituacaoPedido.Cancelado)]
    [InlineData("1", SituacaoPedido.Aberto)]
    public void ConvertTo_EnumPorTexto_IgnoraCaixaEAceitaNumero(string valor, SituacaoPedido esperado)
    {
        Assert.Equal(esperado, DataValue.ConvertTo<SituacaoPedido>(valor));
        Assert.Equal(esperado, DataValue.ConvertTo<SituacaoPedido?>(valor));
    }

    [Fact]
    public void ConvertTo_EnumPorNumeroDeOutroTipoInteiro_ConverteValorSubjacente()
    {
        Assert.Equal(SituacaoPedido.Faturado, DataValue.ConvertTo<SituacaoPedido>(2L));
        Assert.Equal(SituacaoPedido.Cancelado, DataValue.ConvertTo<SituacaoPedido?>((short)3));
        Assert.Equal(SituacaoPedido.Aberto, DataValue.ConvertTo<SituacaoPedido>(1m));
    }

    [Fact]
    public void ConvertTo_EnumComNomeInexistente_LancaArgumentException()
    {
        Assert.Throws<ArgumentException>(() => DataValue.ConvertTo<SituacaoPedido>("Devolvido"));
    }

    [Fact]
    public void ConvertTo_EnumComNumeroForaDoTipoSubjacente_LancaOverflowException()
    {
        Assert.Throws<OverflowException>(() => DataValue.ConvertTo<SituacaoPedido>(long.MaxValue));
    }

    [Fact]
    public void ConvertTo_GuidDeBytesOuTexto_PreservaValor()
    {
        var codigo = Guid.NewGuid();
        Assert.Equal(codigo, DataValue.ConvertTo<Guid>(codigo.ToByteArray()));
        Assert.Equal(codigo, DataValue.ConvertTo<Guid?>(codigo.ToString()));
    }

    [Fact]
    public void ConvertTo_DateTimeUtcParaDateTimeOffset_PreservaInstanteComOffsetZero()
    {
        var instante = new DateTime(2026, 12, 2, 18, 30, 0, DateTimeKind.Utc);

        var convertido = DataValue.ConvertTo<DateTimeOffset>(instante);

        Assert.Equal(TimeSpan.Zero, convertido.Offset);
        Assert.Equal(instante, convertido.UtcDateTime);
    }

    [Fact]
    public void ConvertTo_TextoComOffset_PreservaOffsetOriginal()
    {
        var convertido = DataValue.ConvertTo<DateTimeOffset?>("2026-12-02T15:30:00-03:00");

        Assert.Equal(new DateTimeOffset(2026, 12, 2, 15, 30, 0, TimeSpan.FromHours(-3)), convertido);
        Assert.Equal(TimeSpan.FromHours(-3), convertido!.Value.Offset);
    }

    [Fact]
    public void ConvertTo_TiposDeDataEHora_ConverteDeDateTimeTimeSpanETexto()
    {
        Assert.Equal(new DateOnly(2026, 12, 2), DataValue.ConvertTo<DateOnly>(new DateTime(2026, 12, 2, 23, 59, 0)));
        Assert.Equal(new DateOnly(2026, 2, 28), DataValue.ConvertTo<DateOnly?>("2026-02-28"));
        Assert.Equal(new TimeOnly(8, 15, 30), DataValue.ConvertTo<TimeOnly>(new TimeSpan(8, 15, 30)));
        Assert.Equal(new TimeOnly(23, 5), DataValue.ConvertTo<TimeOnly>("23:05"));
        Assert.Equal(new TimeSpan(1, 2, 3, 4), DataValue.ConvertTo<TimeSpan>("1.02:03:04"));
    }

    [Fact]
    public void ConvertTo_DecimalEmTextoComCulturaPtBr_UsaCulturaInvariante()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-BR");

            Assert.Equal(1234.56m, DataValue.ConvertTo<decimal>("1234.56"));
            Assert.Equal(0.125m, DataValue.ConvertTo<decimal?>("0.125"));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void ConvertTo_NumerosEntreTiposCompativeis_ConverteSemPerderValor()
    {
        Assert.Equal(42, DataValue.ConvertTo<int>(42L));
        Assert.Equal(19.9m, DataValue.ConvertTo<decimal>(19.9));
        Assert.True(DataValue.ConvertTo<bool>(1L));
        Assert.False(DataValue.ConvertTo<bool?>(0L));
        Assert.Equal("7", DataValue.ConvertTo<string>(7L));
    }

    [Fact]
    public void ConvertTo_ValorForaDoIntervalo_LancaOverflowException()
    {
        Assert.Throws<OverflowException>(() => DataValue.ConvertTo<int>(long.MaxValue));
        Assert.Throws<OverflowException>(() => DataValue.ConvertTo<byte?>(-1L));
    }

    [Fact]
    public void ConvertTo_TextoNaoNumerico_LancaFormatException()
    {
        Assert.Throws<FormatException>(() => DataValue.ConvertTo<int>("quarenta"));
        Assert.Throws<FormatException>(() => DataValue.ConvertTo<Guid>("não é guid"));
    }

    [Theory]
    [InlineData(typeof(Guid), DbType.Guid)]
    [InlineData(typeof(byte[]), DbType.Binary)]
    [InlineData(typeof(DateTimeOffset), DbType.DateTimeOffset)]
    [InlineData(typeof(DateOnly), DbType.Date)]
    [InlineData(typeof(TimeOnly), DbType.Time)]
    [InlineData(typeof(TimeSpan), DbType.Time)]
    [InlineData(typeof(bool), DbType.Boolean)]
    [InlineData(typeof(byte), DbType.Byte)]
    [InlineData(typeof(short), DbType.Int16)]
    [InlineData(typeof(int), DbType.Int32)]
    [InlineData(typeof(long), DbType.Int64)]
    [InlineData(typeof(decimal), DbType.Decimal)]
    [InlineData(typeof(double), DbType.Double)]
    [InlineData(typeof(DateTime), DbType.DateTime)]
    [InlineData(typeof(string), DbType.String)]
    [InlineData(typeof(SituacaoPedido), DbType.Int32)]
    [InlineData(typeof(DBNull), DbType.String)]
    public void InferDbType_TipoClr_RetornaDbTypeCorrespondente(Type tipo, DbType esperado)
    {
        Assert.Equal(esperado, DataValue.InferDbType(tipo));
    }

    [Fact]
    public void ParamDbType_ValorNuloSemTipoExplicito_InfereStringEPreservaDbNull()
    {
        var parametro = new TramaSqlParameter("nota", null);

        Assert.Same(DBNull.Value, parametro.ParamValue);
        Assert.Equal(DbType.String, parametro.ParamDbType);
    }

    [Fact]
    public void ParamDbType_ValorEnum_InfereTipoSubjacente()
    {
        var parametro = new TramaSqlParameter("situacao", SituacaoPedido.Cancelado);

        Assert.Equal(DbType.Int32, parametro.ParamDbType);
        parametro.ParamDbType = DbType.String;
        Assert.Equal(DbType.String, parametro.ParamDbType);
        parametro.ResetDbType();
        Assert.Equal(DbType.Int32, parametro.ParamDbType);
    }
}
