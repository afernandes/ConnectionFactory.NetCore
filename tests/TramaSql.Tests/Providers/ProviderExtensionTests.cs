using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;

namespace TramaSql.Tests;

public sealed class ProviderExtensionTests
{
    [Fact]
    public async Task Query_FabricaPorSessao_RecebeNomesDoDialetoEPreservaConversaoPadrao()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        var dialect = new ParameterOnlyDialect();
        var converters = TypeConverters.Empty.With<PedidoId>(v => new PedidoId(Convert.ToInt64(v)), id => id.Valor);
        using var standard = new TramaSqlConnection(db, dialect, leaveOpen: true)
        {
            Options = new SessionOptions { Converters = converters }
        };
        var names = new List<string>();
        var id = new PedidoId(3);
        using var custom = new TramaSqlConnection(db, dialect, leaveOpen: true)
        {
            Options = standard.Options with
            {
                ParameterFactory = new ParameterFactoryProbe((command, name, value, definition) =>
                {
                    Assert.IsType<SqliteCommand>(command);
                    Assert.Null(definition);
                    names.Add(name);
                    return value is PedidoId { Valor: 3 }
                        ? new SqliteParameter { SqliteType = SqliteType.Integer, Value = 9L }
                        : null;
                })
            }
        };

        Assert.Equal(3, standard.QuerySingle<int>(Sql.Interpolated($"SELECT {id}")));
        Assert.Equal(9, await custom.QuerySingleAsync<int>(Sql.Interpolated($"SELECT {id}")));
        var ids = new[] { id, new PedidoId(4) };
        Assert.Equal(1, custom.QuerySingle<int>(Sql.Interpolated($"SELECT 1 WHERE 9 IN {Sql.List(ids)}")));
        Assert.Equal(4, custom.QuerySingle<int>("SELECT :id", new Dictionary<string, object?> { ["id"] = ids[1] }));
        Assert.Equal(new[] { ":p0", ":p0", ":p1", ":id" }, names);
        Assert.Equal(3, standard.QuerySingle<int>(Sql.Interpolated($"SELECT {id}")));

        custom.Execute("CREATE TABLE itens (id INTEGER)");
        var rows = Enumerable.Repeat(new { id }, 24);
        Assert.Equal(24, await custom.ExecuteManyAsync("INSERT INTO itens VALUES (:id)", rows));
        Assert.Equal(216, standard.QuerySingle<int>("SELECT SUM(id) FROM itens"));
    }

    [Fact]
    public void Query_ParametroExplicitoNulo_PreservaMetadadosEAceitaValorNativo()
    {
        var definition = new TramaSqlParameter("nome", DbType.String, 12) { IsNullable = false };
        using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"))
        {
            Options = new SessionOptions
            {
                ParameterFactory = new ParameterFactoryProbe((command, name, value, parameter) =>
                {
                    Assert.Same(definition, parameter);
                    Assert.Same(DBNull.Value, value);
                    Assert.Equal("@nome", name);
                    return new SqliteParameter { Value = "adaptado" };
                }),
                ConfigureCommand = command =>
                {
                    var bound = Assert.IsType<SqliteParameter>(Assert.Single(command.Parameters));
                    Assert.Equal("@nome", bound.ParameterName);
                    Assert.Equal(DbType.String, bound.DbType);
                    Assert.Equal(12, bound.Size);
                    Assert.False(bound.IsNullable);
                }
            }
        };
        Assert.Equal("adaptado", session.QuerySingle<string>("SELECT @nome", definition));
    }

    [Fact]
    public void FromTransaction_InspetorExterno_VerificaAssociacaoEComandoSemAssumirPosse()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        using var other = new SqliteConnection("Data Source=:memory:");
        db.Open();
        other.Open();
        using var tx = db.BeginTransaction();
        int sessionChecks = 0;
        int commandChecks = 0;
        bool active = true;
        var options = new SessionOptions
        {
            TransactionStateInspector = new TransactionStateProbe((current, connection, command) =>
            {
                Assert.Same(tx, current);
                Assert.Same(db, connection);
                if (command == null) sessionChecks++;
                else
                {
                    Assert.Same(db, command.Connection);
                    commandChecks++;
                }
                return active;
            })
        };
        Assert.Throws<ArgumentException>(() => TramaSqlConnection.FromTransaction(other, tx, options));
        Assert.Equal(0, sessionChecks);
        using (var borrowed = TramaSqlConnection.FromTransaction(db, tx, options))
        {
            Assert.Equal(1, sessionChecks);
            Assert.Equal(42, borrowed.QuerySingle<int>("SELECT 42"));
            Assert.Equal(1, commandChecks);
            active = false;
            Assert.Throws<InvalidOperationException>(() => borrowed.Execute("SELECT 1"));
            Assert.Throws<ArgumentException>(() => TramaSqlConnection.FromTransaction(db, tx, options));
        }
        tx.Rollback();
        Assert.Equal(ConnectionState.Open, db.State);
    }

    [SqlServerFact]
    public async Task ExecuteManyAsync_FabricaFalhaNoSegundoItem_PreservaSomenteSaidaExecutada()
    {
        using var session = new TramaSqlConnection(new SqlConnection(Environment.GetEnvironmentVariable("TRAMASQL_TEST_SQLSERVER")))
        {
            Options = new SessionOptions
            {
                ParameterFactory = new ParameterFactoryProbe((command, name, value, definition) =>
                {
                    if (name == "@n" && Equals(value, 2)) throw new FormatException("Invalid input");
                    return name == "@total" ? new SqlParameter { SqlDbType = SqlDbType.Int, Value = -99 } : null;
                })
            }
        };
        var items = Enumerable.Range(1, 2).Select(n => new[]
        {
            new TramaSqlParameter("total", -1) { ParamDirection = ParameterDirection.Output },
            new TramaSqlParameter("n", n)
        }).ToArray();
        const string sql = "SET @total = @n";
        await Assert.ThrowsAsync<FormatException>(() => session.ExecuteManyAsync(sql, items));
        Assert.Equal(1, items[0][0].ParamValue);
        Assert.Equal(-1, items[1][0].ParamValue);
        Assert.Throws<FormatException>(() => session.Execute(sql, items[1]));
        Assert.Equal(-1, items[1][0].ParamValue);
    }

    [SqlServerFact]
    public async Task ExecuteManyAsync_FabricaNativa_CopiaSaidaDoParametroDeCadaItem()
    {
        using var session = new TramaSqlConnection(new SqlConnection(Environment.GetEnvironmentVariable("TRAMASQL_TEST_SQLSERVER")))
        {
            Options = new SessionOptions
            {
                ParameterFactory = new ParameterFactoryProbe((command, name, value, definition) =>
                    definition?.ParamDirection == ParameterDirection.Output
                        ? new SqlParameter { SqlDbType = SqlDbType.Decimal, Value = value }
                        : null),
                ConfigureCommand = command =>
                {
                    var bound = Assert.IsType<SqlParameter>(command.Parameters["@total"]);
                    Assert.Equal(ParameterDirection.Output, bound.Direction);
                    Assert.Equal(10, bound.Precision);
                    Assert.Equal(2, bound.Scale);
                }
            }
        };
        var items = Enumerable.Range(1, 2).Select(n => new[]
        {
            new TramaSqlParameter("n", n),
            new TramaSqlParameter("total") { ParamDirection = ParameterDirection.Output, Precision = 10, Scale = 2 }
        }).ToArray();
        await session.ExecuteManyAsync("SET @total = @n + 0.25", items);
        Assert.Equal(new object?[] { 1.25m, 2.25m }, items.Select(item => item[1].ParamValue));
    }
}
