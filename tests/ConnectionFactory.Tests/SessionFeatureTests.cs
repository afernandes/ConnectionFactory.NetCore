using System.Data.Common;
using System.Diagnostics;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;

namespace ConnectionFactory.Tests;

public sealed class SessionFeatureTests
{
    [Fact]
    public async Task ExecuteMany_SQLite_RespeitaCardinalidadeETransacaoExterna()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await VerifyWrites(connection, "pedido");
    }

    [SqlServerFact]
    public async Task ExecuteMany_SqlServer_RespeitaCardinalidadeETransacaoExterna()
    {
        await using var connection = new SqlConnection(Environment.GetEnvironmentVariable("CF_TEST_SQLSERVER"));
        await VerifyWrites(connection, "#pedido");
    }

    [PostgreSqlFact]
    public async Task ExecuteMany_PostgreSql_RespeitaCardinalidadeETransacaoExterna()
    {
        await using var connection = new Npgsql.NpgsqlConnection(Environment.GetEnvironmentVariable("CF_TEST_POSTGRESQL"));
        await VerifyWrites(connection, "pedido", temporary: true);
    }

    private static async Task VerifyWrites(DbConnection db, string table, bool temporary = false)
    {
        await db.OpenAsync();
        await using var setup = new CfConnection(db, null, leaveOpen: true);
        string insert = $"INSERT INTO {table} (id) VALUES (@id)";
        string count = $"SELECT COUNT(*) FROM {table}";
        setup.Execute($"CREATE {(temporary ? "TEMPORARY " : "")}TABLE {table} (id int PRIMARY KEY)");

        var rows = Enumerable.Range(1, 1000).Select(id => new { id });
        Assert.Equal(0, setup.ExecuteMany(insert, Array.Empty<object>()));
        Assert.Equal(0, await setup.ExecuteManyAsync(insert, Array.Empty<object>()));
        Assert.Throws<ArgumentException>(() => setup.Execute(insert, (object)rows));
        Assert.Equal(0, setup.QuerySingle<int>(count));
        int enumerations = 0;
        IEnumerable<object> Once()
        {
            Assert.Equal(1, ++enumerations);
            foreach (var row in rows) yield return row;
        }

        await using (var tx = await db.BeginTransactionAsync())
        {
            await using (var session = CfConnection.FromTransaction(db, tx))
            {
                Assert.Equal(1000, await session.ExecuteManyAsync(insert, Once()));
                Assert.Equal(1000, session.QuerySingle<int>(count));
                Assert.Equal(500500, session.QuerySingle<int>($"SELECT SUM(id) FROM {table}"));
                await using var direct = db.CreateCommand();
                direct.Transaction = tx;
                direct.CommandText = $"INSERT INTO {table} (id) VALUES (1001)";
                Assert.Equal(1, await direct.ExecuteNonQueryAsync());
                Assert.Equal(1001, session.QuerySingle<int>(count));
            }
            await tx.RollbackAsync();
        }
        Assert.Equal(0, setup.QuerySingle<int>(count));

        using (var tx = db.BeginTransaction())
        {
            using var session = CfConnection.FromTransaction(db, tx);
            Assert.Equal(1, session.ExecuteMany(insert, new[] { new CfParameter("id", 42) }));
            tx.Commit();
            Assert.Throws<InvalidOperationException>(() => session.QuerySingle<int>(count));
        }
        Assert.Equal(1, setup.QuerySingle<int>(count));
        Assert.Equal(42, setup.QuerySingle<int>("SELECT @id", new CfParameter("id", 42)));
        using (var tx = db.BeginTransaction())
        {
            using var session = CfConnection.FromTransaction(db, tx);
            await Assert.ThrowsAnyAsync<DbException>(() => session.ExecuteManyAsync(insert, new[] { new { id = 2 }, new { id = 42 } }));
            tx.Rollback();
        }
        using (var tx = db.BeginTransaction())
        {
            using var session = CfConnection.FromTransaction(db, tx);
            using var cancellation = new CancellationTokenSource();
            IEnumerable<object> CancelAfterFirst()
            {
                yield return new { id = 3 };
                cancellation.Cancel();
                yield return new { id = 4 };
            }
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                session.ExecuteManyAsync(insert, CancelAfterFirst(), cancellationToken: cancellation.Token));
            Assert.Equal(2, session.QuerySingle<int>(count));
            tx.Rollback();
        }
        Assert.Equal(1, setup.QuerySingle<int>(count));
    }

    [Fact]
    public async Task FromTransaction_ConexaoFechadaPeloDono_PreservaEstadoFechado()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var tx = db.BeginTransaction();
        using var session = CfConnection.FromTransaction(db, tx);
        db.Close();
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.QueryAsync<int>("SELECT 1"));
        Assert.Equal(System.Data.ConnectionState.Closed, db.State);
    }

    [SqlServerFact]
    public void Query_ConstrutorComInteiroNativoNulo_RespeitaModoHerdado()
    {
        using var session = new CfConnection(new SqlConnection(Environment.GetEnvironmentVariable("CF_TEST_SQLSERVER")))
        {
            Options = new SessionOptions { StrictMapping = true }
        };
        var sql = Sql.Text("SELECT CAST(NULL AS bigint) AS codigo, CAST(1 AS decimal(4,2)) AS Total");
        Assert.Throws<CfException>(() => session.QuerySingle<PedidoResumo>(sql, new QueryOptions { OperationName = "LerPedido" }));
        Assert.Equal(0, session.QuerySingle<PedidoResumo>(sql, new QueryOptions { StrictMapping = false }).Id);
    }

    [Fact]
    public void FromTransaction_ConexaoDiferente_RejeitaAssociacao()
    {
        using var first = new SqliteConnection("Data Source=:memory:");
        using var second = new SqliteConnection("Data Source=:memory:");
        first.Open();
        second.Open();
        using var tx = first.BeginTransaction();
        Assert.Throws<ArgumentException>(() => CfConnection.FromTransaction(second, tx));
    }

    [Fact]
    public async Task Query_ConversoresDeSessoesDistintas_PreservaTiposENulabilidade()
    {
        static CfConnection Session(int offset) => new(new SqliteConnection("Data Source=:memory:"))
        {
            Options = new SessionOptions
            {
                StrictMapping = true,
                Converters = TypeConverters.Empty.With<PedidoId>(
                    value => new PedidoId(Convert.ToInt64(value) + offset), id => id.Valor - offset)
            }
        };

        static async Task Check(CfConnection session, int offset)
        {
            var id = new PedidoId(42 + offset);
            var query = Sql.Text("SELECT @id AS Id, @prev AS Anterior", new { id, prev = (PedidoId?)id });
            var read = await session.QuerySingleAsync<PedidoConvertido>(query);
            Assert.Equal(id, read.Id);
            Assert.Equal(id, read.Anterior);
            Assert.Equal(42, session.QuerySingle<int>(Sql.Interpolated($"SELECT {id}")));
            Assert.Equal(id, await session.QueryFirstAsync<PedidoId>("SELECT 42"));
            Assert.Null(session.QuerySingle<PedidoId?>("SELECT NULL"));
            Assert.Throws<CfException>(() => session.QuerySingle<PedidoId>("SELECT NULL"));
            Assert.Throws<CfException>(() => session.QuerySingle<PedidoConvertido>("SELECT NULL AS Id"));
            Assert.Equal(default, session.QuerySingle<PedidoConvertido>(Sql.Text("SELECT NULL AS Id"),
                new QueryOptions { StrictMapping = false }).Id);
            Assert.Equal(1, session.QuerySingle<int>(Sql.Interpolated($"SELECT 1 WHERE 42 IN {Sql.List(new[] { id })}")));
        }

        using var first = Session(0);
        using var second = Session(100);
        await Task.WhenAll(Task.Run(() => Check(first, 0)), Task.Run(() => Check(second, 100)));
    }

    [Fact]
    public async Task StreamAsync_InterrupcaoDeUmConjunto_AvancaParaOProximo()
    {
        await using var session = new CfConnection(new SqliteConnection("Data Source=:memory:"));
        await using var grids = await session.QueryMultipleAsync(Sql.Text("SELECT 1; SELECT 2 UNION ALL SELECT 3; SELECT 4"));
        Assert.Equal(1, grids.ReadSingle<int>());
        await foreach (var value in grids.StreamAsync<int>())
        {
            Assert.Equal(2, value);
            Assert.Throws<InvalidOperationException>(() => grids.Read<int>());
            break;
        }
        Assert.Equal(4, await grids.ReadSingleAsync<int>());
        Assert.Throws<ObjectDisposedException>(() => grids.Read<int>());
        using var many = session.QueryMultiple(Sql.Text("SELECT 1 UNION ALL SELECT 2"));
        Assert.Throws<InvalidOperationException>(() => many.ReadSingle<int>());
        using var empty = session.QueryMultiple(Sql.Text("SELECT 1 WHERE 0=1"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => empty.ReadSingleAsync<int>());
    }

    [Fact]
    public void Query_ProjecoesAcimaDoLimite_PreservaOrdinaisEValores()
    {
        using var session = new CfConnection(new SqliteConnection("Data Source=:memory:"))
        {
            Options = new SessionOptions { StrictMapping = true }
        };
        for (int round = 0; round < 3; round++)
        {
            for (int i = 0; i < 33; i++)
            {
                string fields = i % 2 == 0 ? "@id AS codigo, 2 AS Total" : "2 AS Total, @id AS codigo";
                var row = session.QuerySingle<PedidoResumo>(Sql.Text($"SELECT {fields}, 0 AS coluna{i}", new { id = i + round }));
                Assert.Equal(i + round, row.Id);
                Assert.Equal(2m, row.Total);
            }
        }
    }

    [Fact]
    public void For_PlanoAquecido_NaoAlocaPorConsulta()
    {
        using var table = new System.Data.DataTable();
        table.Columns.Add("Id", typeof(long));
        using var reader = table.CreateDataReader();
        for (int i = 0; i < 1000; i++) RowMapper<long>.For(reader, true);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100_000; i++) RowMapper<long>.For(reader, true);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public async Task StreamAsync_CancelamentoDuranteConjunto_EncerraLeitor()
    {
        using var session = new CfConnection(new SqliteConnection("Data Source=:memory:"));
        await using var results = await session.QueryMultipleAsync(Sql.Text("SELECT 1 UNION ALL SELECT 2; SELECT 3"));
        using var cancellation = new CancellationTokenSource();
        await using var iterator = results.StreamAsync<int>(cancellation.Token).GetAsyncEnumerator();
        Assert.True(await iterator.MoveNextAsync());
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await iterator.MoveNextAsync());
        Assert.Throws<ObjectDisposedException>(() => results.Read<int>());
        Assert.Equal(42, session.QuerySingle<int>("SELECT 42"));
    }

    [Fact]
    public void ConfigureCommand_Oracle_AplicaPersonalizacaoAposConfiguracaoDoDriver()
    {
        using var db = new Oracle.ManagedDataAccess.Client.OracleConnection { BindByName = false };
        using var session = new CfConnection(db, null, leaveOpen: true)
        {
            Options = new SessionOptions
            {
                ConfigureCommand = command =>
                {
                    var oracle = Assert.IsType<Oracle.ManagedDataAccess.Client.OracleCommand>(command);
                    Assert.True(oracle.BindByName);
                    Assert.Single(oracle.Parameters);
                    oracle.FetchSize = 32768;
                }
            }
        };
        using var lease = new CommandLease(session, Sql.Text("SELECT :id FROM DUAL", new { id = 1 }), null, "Query");
        Assert.Equal(32768, ((Oracle.ManagedDataAccess.Client.OracleCommand)lease.Command).FetchSize);
    }

    [SqlServerFact]
    public async Task ExecuteManyAsync_ContagemDesconhecida_CopiaSaidasDeCadaItem()
    {
        using var session = new CfConnection(new SqlConnection(Environment.GetEnvironmentVariable("CF_TEST_SQLSERVER")));
        var outputs = Enumerable.Range(1, 3).Select(i => new[]
        {
            new CfParameter("id", i),
            new CfParameter("dobro", System.Data.DbType.Int32) { ParamDirection = System.Data.ParameterDirection.Output }
        }).ToArray();
        Assert.Equal(-1, await session.ExecuteManyAsync("SET @dobro = @id * 2", outputs));
        Assert.Equal(new object?[] { 2, 4, 6 }, outputs.Select(item => item[1].ParamValue));
    }

    [Fact]
    public async Task StreamAsync_NomePadraoEConfigurado_PublicaAtividadesDistintas()
    {
        var observed = new System.Collections.Concurrent.ConcurrentBag<string>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == CfDiagnostics.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity => observed.Add(activity.OperationName)
        };
        ActivitySource.AddActivityListener(listener);
        int commands = 0;
        using var session = new CfConnection(new SqliteConnection("Data Source=:memory:"))
        {
            Options = new SessionOptions { ConfigureCommand = command =>
            {
                Assert.Equal("SELECT 1", command.CommandText);
                commands++;
            } }
        };
        foreach (var options in new QueryOptions?[] { null, new() { OperationName = "ConsultarFila" } })
            await foreach (var value in session.StreamAsync<int>(Sql.Text("SELECT 1"), options))
                Assert.Equal(1, value);
        Assert.Equal(2, commands);
        Assert.Contains("StreamAsync", observed);
        Assert.Contains("ConsultarFila", observed);
    }
}
