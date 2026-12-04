// Composition root. Logik, data og konsol kobles kun her.
//
//   dotnet run -c Release --project src/Crawler.Experiments -- <skalering|backpressure|fejl|stabilitet|alle> [--reps 5] [--minutes 30]
using Crawler.Experiments.Data;
using Crawler.Experiments.Logic;
using Crawler.Experiments.Ui;

ExperimentCommand command;
try
{
    command = CommandLine.Parse(args);
}
catch (ArgumentException ex)
{
    Console.WriteLine(ex.Message);
    Console.WriteLine(CommandLine.Usage);
    Environment.ExitCode = 1;
    return;
}

var root = SolutionRoot.Find();
var stamp = DateTime.Now.ToString("yyyy-MM-dd_HHmmss", System.Globalization.CultureInfo.InvariantCulture);
var store = new ResultFiles(Path.Combine(root, "results", stamp));
store.WriteEnvironment(root);

using var server = new MockServerHost(root);
var session = new ExperimentSession(
    new CrawlMeasurer(new PageFetcherFactory(ExperimentCatalog.RequestTimeout)),
    server,
    new MockLatencyProbe(),
    store,
    new ConsoleStatus());

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};
AppDomain.CurrentDomain.ProcessExit += (_, _) => server.Stop();

Console.WriteLine($"Eksperiment: {command.Experiment}  reps={command.Repetitions.ToString(System.Globalization.CultureInfo.InvariantCulture)}  minutes={command.Minutes.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
Console.WriteLine($"Rådata: {store.Folder}");

try
{
    await session.RunAsync(ExperimentCatalog.Select(command.Experiment), command.Repetitions, command.Minutes, cts.Token);
}
catch (OperationCanceledException)
{
    Console.WriteLine("Stoppet.");
}
finally
{
    server.Stop();
}
