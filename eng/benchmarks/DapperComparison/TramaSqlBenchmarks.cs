using System.ComponentModel;
using System.Linq;
using BenchmarkDotNet.Attributes;
using TramaSql;

namespace Dapper.Tests.Performance;

[Description("TramaSql")]
public class TramaSqlBenchmarks : BenchmarkBase
{
    private const string SelectById = "select * from Posts where Id = @Id";
    private readonly QueryOptions _strict = new QueryOptions { StrictMapping = true };
    private TramaSqlConnection _session;

    [GlobalSetup]
    public void Setup()
    {
        BaseSetup();
        _session = new TramaSqlConnection(_connection, SqlServerDialect.Instance);
        var sql = Sql.Text(SelectById, new { Id = 1 });
        var expected = _connection.QueryFirstOrDefault<Post>(SelectById, new { Id = 1 });
        var actual = _session.QueryFirstOrDefault<Post>(sql, _strict);
        if (expected is null || actual is null || typeof(Post).GetProperties().Any(p =>
            !Equals(p.GetValue(expected), p.GetValue(actual))))
            throw new System.InvalidOperationException("The strict projection differs from Dapper.");
    }

    [GlobalCleanup]
    public void Cleanup() => _session?.Dispose();

    [Benchmark(Description = "Query<T> (buffered)")]
    public Post QueryBuffered()
    {
        Step();
        return _session.Query<Post>(Sql.Text(SelectById, new { Id = i })).First();
    }

    [Benchmark(Description = "Query<T> (buffered, strict)")]
    public Post QueryBufferedStrict()
    {
        Step();
        return _session.Query<Post>(Sql.Text(SelectById, new { Id = i }), _strict).First();
    }

    [Benchmark(Description = "QueryFirstOrDefault<T>")]
    public Post QueryFirstOrDefault()
    {
        Step();
        return _session.QueryFirstOrDefault<Post>(Sql.Text(SelectById, new { Id = i }));
    }

    [Benchmark(Description = "QueryFirstOrDefault<T> (strict)")]
    public Post QueryFirstOrDefaultStrict()
    {
        Step();
        return _session.QueryFirstOrDefault<Post>(Sql.Text(SelectById, new { Id = i }), _strict);
    }

    [Benchmark(Description = "Query<dynamic> (buffered)")]
    public dynamic QueryBufferedDynamic()
    {
        Step();
        using var command = _session.CreateTramaSqlCommand();
        return command.QueryForList(SelectById, new { Id = i }).First();
    }

    [Benchmark(Description = "Query<T> (unbuffered)")]
    public Post QueryUnbuffered()
    {
        Step();
        using var command = _session.CreateTramaSqlCommand();
        return command.LazyLoadForObjects<Post>(TramaSqlCommandType.Text, SelectById, new { Id = i }).First();
    }

    [Benchmark(Description = "Query<dynamic> (unbuffered)")]
    public dynamic QueryUnbufferedDynamic()
    {
        Step();
        using var command = _session.CreateTramaSqlCommand();
        return command.LazyLoadForObjects(TramaSqlCommandType.Text, SelectById, new { Id = i }).First();
    }
}
