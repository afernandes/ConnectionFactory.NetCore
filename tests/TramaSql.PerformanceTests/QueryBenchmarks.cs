using System.Data.Common;
using BenchmarkDotNet.Attributes;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;

namespace TramaSql.PerformanceTests;

[MemoryDiagnoser]
public class QueryBenchmarks
{
    private DbConnection _connection = null!;
    private TramaSqlConnection _session = null!;
    private string _text = null!;
    private Sql _query = null!;
    private object _parameters = null!;
    private readonly QueryOptions _strict = new() { StrictMapping = true };

    [Params(1, 100, 1000)]
    public int Rows { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var server = Environment.GetEnvironmentVariable("TRAMASQL_BENCH_SQLSERVER");
        bool sqlite = string.IsNullOrWhiteSpace(server);
        _connection = sqlite ? new SqliteConnection("Data Source=:memory:") : new SqlConnection(server);
        _connection.Open();
        _session = new TramaSqlConnection(_connection, sqlite ? SqliteDialect.Instance : SqlServerDialect.Instance);
        string table = sqlite ? "pedido" : "#pedido";
        using (var ddl = _connection.CreateCommand())
        {
            ddl.CommandText = $"CREATE TABLE {table}(Id BIGINT PRIMARY KEY, Nome varchar(64) NOT NULL)";
            ddl.ExecuteNonQuery();
        }
        // Keep both ORMs' parameter binders and materializers cold until the measured query.
        using (var transaction = _connection.BeginTransaction())
        using (var insert = _connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = $"INSERT INTO {table} (Id, Nome) VALUES (@Id, @Nome)";
            var id = insert.CreateParameter();
            id.ParameterName = "@Id";
            insert.Parameters.Add(id);
            var nome = insert.CreateParameter();
            nome.ParameterName = "@Nome";
            insert.Parameters.Add(nome);
            for (int i = 1; i <= 1000; i++)
            {
                id.Value = (long)i;
                nome.Value = $"Pedido {i}";
                insert.ExecuteNonQuery();
            }
            transaction.Commit();
        }
        _text = $"SELECT Id, Nome FROM {table} WHERE Id <= @Limite ORDER BY Id";
        _parameters = new { Limite = Rows };
        _query = Sql.Text(_text, _parameters);
    }

    [Benchmark(Baseline = true)]
    public List<PedidoLinha> DapperQuery() => _connection.Query<PedidoLinha>(_text, _parameters).AsList();

    [Benchmark]
    public List<PedidoLinha> TramaSqlQuery() => _session.Query<PedidoLinha>(_query);

    [Benchmark]
    public List<PedidoLinha> TramaSqlStrict() => _session.Query<PedidoLinha>(_query, _strict);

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
        foreach (var rows in new[] { AdoNet(), DapperQuery(), TramaSqlQuery(), TramaSqlStrict(), DapperStrictPrototype() })
        {
            if (!rows.Select(row => (row.Id, row.Nome)).SequenceEqual(expected))
                throw new InvalidOperationException($"Resultado divergente na consulta de {Rows} pedidos.");
        }
    }

    [GlobalCleanup]
    public void Cleanup() => _session.Dispose();
}
