namespace ConnectionFactory.Tests;

public sealed class SqlCompositionTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void QuerySingle_DicionarioAlteradoEntreExecucoes_VinculaOsValoresAtuais(bool generico)
    {
        using var session = new CfConnection(new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"));
        System.Collections.IDictionary valores = generico
            ? new Dictionary<string, object?>()
            : new System.Collections.Hashtable();
        valores["a"] = 2;
        valores["b"] = 7;
        var query = Sql.Text("SELECT @b * 10 + @a", valores);
        Assert.Equal(72, session.QuerySingle<int>(query));
        valores["a"] = 5;
        Assert.Equal(75, session.QuerySingle<int>(query));
    }

    [Fact]
    public void Bind_FragmentoComLista_UsaUmContadorEOsParametrosDoDialeto()
    {
        var sink = new RecordingParameterSink();
        var filtro = Sql.Interpolated($"Id IN {Sql.List(new[] { 2, 7 })}");
        var consulta = Sql.Interpolated($"SELECT {4} WHERE {filtro} AND Situacao = {"ativo"}");

        var texto = consulta.Bind(sink, new ParameterOnlyDialect());
        Assert.Equal("SELECT :p0 WHERE Id IN (:p1, :p2) AND Situacao = :p3", texto);
        Assert.Equal(new (string, object?)[] { (":p0", 4), (":p1", 2), (":p2", 7), (":p3", "ativo") }, sink.Parameters);
    }

    [Fact]
    public void GetLastIdentitySql_DialetosComESemCapacidade_PreservaChamadaLegada()
    {
        ISqlDialect semIdentidade = new ParameterOnlyDialect();
        Assert.False(semIdentidade is IIdentityDialect);
        Assert.Throws<NotSupportedException>(semIdentidade.GetLastIdentitySql);
        foreach (ISqlDialect dialect in new ISqlDialect[] { SqliteDialect.Instance, SqlServerDialect.Instance })
        {
            var identidade = Assert.IsAssignableFrom<IIdentityDialect>(dialect);
            Assert.Equal(dialect.GetLastIdentitySql(), identidade.GetLastIdentitySql());
        }
    }
}
