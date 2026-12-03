using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;

namespace TramaSql.Tests;

public sealed class ExternalBindingTests
{
    [Fact]
    public void BindTo_VinculoAquecidoAlternaDialetos_UsaNomeDoDialetoEValorAtual()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        var parametros = new RegistroComCodigo();
        ISqlDialect[] dialects = [SqliteDialect.Instance, SqlServerDialect.Instance, new ParameterOnlyDialect()];
        for (int i = 0; i < 36; i++)
        {
            var dialect = dialects[i % dialects.Length];
            var nome = dialect.ParameterPrefix + nameof(parametros.Id);
            var sql = Sql.Text(dialect.ParameterPrefix == ":" ? "SELECT :Id" : "SELECT @Id", parametros);
            parametros.Id = i;
            using var command = db.CreateCommand();
            sql.BindTo(command, dialect);
            Assert.Equal(nome, Assert.Single(command.Parameters.Cast<SqliteParameter>()).ParameterName);
            Assert.Equal(parametros.Id, command.ExecuteScalar());
        }
    }

    [Fact]
    public void BindTo_FragmentoELista_CompartilhaDialetoParametrosETransacao()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var tx = db.BeginTransaction();
        using var command = db.CreateCommand();
        command.Transaction = tx;
        var name = "D'Ávila";
        var condition = Sql.Interpolated($"{2} IN {Sql.List(new[] { 1, 2 })}");
        var statement = Sql.Interpolated($"SELECT {name} WHERE {condition} AND 1 NOT IN {Sql.List(Array.Empty<int>())}");
        var binding = statement.BindTo(command, new ParameterOnlyDialect());
        Assert.DoesNotContain(name, command.CommandText);
        Assert.Contains(":p0", command.CommandText);
        Assert.Same(tx, command.Transaction);
        Assert.Equal(name, command.ExecuteScalar());
        binding.CopyOutputValues();
        Assert.Throws<ArgumentException>(() => statement.BindTo(command));
    }

    [SqlServerFact, Trait("Provider", "SqlServer")]
    public async Task BindTo_ParametroDeSaida_CopiaValorAposFecharLeitor()
    {
        await using var db = new SqlConnection(Environment.GetEnvironmentVariable("TRAMASQL_TEST_SQLSERVER"));
        await db.OpenAsync();
        await using var command = db.CreateCommand();
        var output = new TramaSqlParameter("total", DbType.Int32) { ParamDirection = ParameterDirection.Output };
        var binding = Sql.Text("SET @total = 42; SELECT 7", output).BindTo(command);
        await using (var reader = await command.ExecuteReaderAsync()) Assert.True(await reader.ReadAsync());
        Assert.Equal(DBNull.Value, output.ParamValue);
        binding.CopyOutputValues();
        Assert.Equal(42, output.ParamValue);
    }
}
