using System.Data.Common;
using BenchmarkDotNet.Attributes;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;

namespace ConnectionFactory.PerformanceTests;

[MemoryDiagnoser]
public class QueryBenchmarks
{
    private DbConnection _connection = null!;
    private CfConnection _session = null!;
    private string _text = null!;
    private Sql _query = null!;
    private object _parameters = null!;
    private readonly QueryOptions _strict = new() { StrictMapping = true };

    [Params(1, 100, 1000)]
    public int Rows { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var server = Environment.GetEnvironmentVariable("CF_BENCH_SQLSERVER");
        bool sqlite = string.IsNullOrWhiteSpace(server);
        _connection = sqlite ? new SqliteConnection("Data Source=:memory:") : new SqlConnection(server);
        _connection.Open();
        _session = new CfConnection(_connection, sqlite ? SqliteDialect.Instance : SqlServerDialect.Instance);
        string table = sqlite ? "pedido" : "#pedido";
        _connection.Execute($"CREATE TABLE {table}(Id BIGINT PRIMARY KEY, Nome varchar(64) NOT NULL)");
        using (var tx = _connection.BeginTransaction())
        {
            _connection.Execute($"INSERT INTO {table} (Id, Nome) VALUES (@Id, @Nome)",
                Enumerable.Range(1, 1000).Select(id => new { Id = (long)id, Nome = $"Pedido {id}" }), tx);
            tx.Commit();
        }
        _text = $"SELECT Id, Nome FROM {table} WHERE Id <= @Limite ORDER BY Id";
        _parameters = new { Limite = Rows };
        _query = Sql.Text(_text, _parameters);
    }

    [Benchmark(Baseline = true)]
    public List<PedidoLinha> DapperQuery() => _connection.Query<PedidoLinha>(_text, _parameters).AsList();

    [Benchmark]
    public List<PedidoLinha> ConnectionFactoryQuery() => _session.Query<PedidoLinha>(_query);

    [Benchmark]
    public List<PedidoLinha> ConnectionFactoryStrict() => _session.Query<PedidoLinha>(_query, _strict);

    [Benchmark]
    public List<PedidoLinha> DapperStrictPrototype()
    {
        using var reader = _connection.ExecuteReader(_text, _parameters);
        int id = reader.GetOrdinal(nameof(PedidoLinha.Id));
        int nome = reader.GetOrdinal(nameof(PedidoLinha.Nome));
        var map = reader.GetRowParser<PedidoLinha>();
        var rows = new List<PedidoLinha>();
        while (reader.Read())
        {
            if (reader.IsDBNull(id) || reader.IsDBNull(nome))
                throw new InvalidOperationException("NULL em membro obrigatório de PedidoLinha.");
            rows.Add(map(reader));
        }
        return rows;
    }

    [Benchmark]
    public List<PedidoLinha> AdoNet()
    {
        using var command = _connection.CreateCommand();
        command.CommandText = _text;
        var param = command.CreateParameter();
        param.ParameterName = "@Limite";
        param.Value = Rows;
        command.Parameters.Add(param);
        using var reader = command.ExecuteReader();
        var result = new List<PedidoLinha>();
        while (reader.Read())
            result.Add(new PedidoLinha { Id = reader.GetInt64(0), Nome = reader.GetString(1) });
        return result;
    }

    public void Verify()
    {
        if (Rows == 1) MappingExperiment.Compare(_connection, _session);
        var expected = Enumerable.Range(1, Rows).Select(id => ((long)id, $"Pedido {id}")).ToArray();
        foreach (var rows in new[] { AdoNet(), DapperQuery(), ConnectionFactoryQuery(), ConnectionFactoryStrict(), DapperStrictPrototype() })
        {
            if (!rows.Select(row => (row.Id, row.Nome)).SequenceEqual(expected))
                throw new InvalidOperationException($"Resultado divergente na consulta de {Rows} pedidos.");
        }
    }

    [GlobalCleanup]
    public void Cleanup() => _session.Dispose();
}
