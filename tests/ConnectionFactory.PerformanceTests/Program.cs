using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Engines;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Running;
using ConnectionFactory.PerformanceTests;

if (args.Length == 2 && args[0] == "--binding")
{
    BindingMeasurements.Run(int.Parse(args[1]));
    return;
}

if (args.Contains("--features"))
{
    await FeatureMeasurements.RunAsync();
    return;
}

if (args.Contains("--verify"))
{
    foreach (int rows in new[] { 1, 100, 1000 })
    {
        var scenario = new QueryBenchmarks { Rows = rows };
        scenario.Setup();
        try { scenario.Verify(); }
        finally { scenario.Cleanup(); }
    }

    Console.WriteLine("Resultados equivalentes nas cinco implementações.");
    return;
}

var config = ManualConfig.Create(DefaultConfig.Instance);
var cold = args.Contains("--cold");
var job = cold
    ? new Job(Job.Dry).WithStrategy(RunStrategy.ColdStart).WithWarmupCount(0).WithLaunchCount(3).WithId("Cold")
    : Job.ShortRun.WithId("Warm");

BenchmarkSwitcher.FromTypes([typeof(QueryBenchmarks)])
    .Run(args.Where(argument => argument != "--cold").ToArray(), config.AddJob(job));
