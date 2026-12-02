using System.Diagnostics;
using Microsoft.Data.Sqlite;

namespace TramaSql.Tests;

public sealed class CommandCleanupTests
{
    [Fact]
    public void Execute_FalhaAoIniciarAtividade_DescartaComandoERestauraContexto()
    {
        var operation = Guid.NewGuid().ToString();
        var parent = Activity.Current;
        var original = new FormatException("Activity start failed");
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == TramaSqlDiagnostics.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> data) =>
                data.Name == operation ? ActivitySamplingResult.AllData : ActivitySamplingResult.None,
            ActivityStarted = activity => { if (activity.OperationName == operation) throw original; }
        };
        ActivitySource.AddActivityListener(listener);
        var db = new CountingSqliteConnection();
        using var session = new TramaSqlConnection(db);
        var error = Assert.Throws<FormatException>(() =>
            session.Execute(Sql.Text("SELECT 1"), new QueryOptions { OperationName = operation }));
        Assert.Same(original, error);
        Assert.Equal(1, db.CommandsDisposed);
        Assert.Same(parent, Activity.Current);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task QueryMultiple_FalhaDoLogger_PreservaErroOriginalEDescartaRecursos(bool async, bool failWhileReading)
    {
        var operation = Guid.NewGuid().ToString();
        var stops = 0;
        var disposals = 0;
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == TramaSqlDiagnostics.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> data) =>
                data.Name == operation ? ActivitySamplingResult.AllData : ActivitySamplingResult.None,
            ActivityStopped = activity => { if (activity.OperationName == operation) stops++; }
        };
        ActivitySource.AddActivityListener(listener);
        var original = new FormatException("Invalid configuration");
        await using var session = new TramaSqlConnection(new SqliteConnection("Data Source=:memory:"))
        {
            Options = new SessionOptions
            {
                Logger = new FailureLogger(),
                ConfigureCommand = command =>
                {
                    command.Disposed += (_, _) => disposals++;
                    if (!failWhileReading) throw original;
                }
            }
        };
        var error = await Record.ExceptionAsync(async () =>
        {
            var query = Sql.Text("SELECT 1 UNION ALL SELECT 2");
            var options = new QueryOptions { OperationName = operation };
            if (async)
            {
                await using var results = await session.QueryMultipleAsync(query, options);
                await results.ReadSingleAsync<int>();
            }
            else
            {
                using var results = session.QueryMultiple(query, options);
                results.ReadSingle<int>();
            }
        });
        if (failWhileReading) Assert.IsType<InvalidOperationException>(error);
        else Assert.Same(original, error);
        Assert.Equal(operation, error!.Data["TramaSql.Operation"]);
        Assert.DoesNotContain("diagnostic provider", error.Message);
        Assert.Equal(1, stops);
        Assert.Equal(1, disposals);
    }
}
