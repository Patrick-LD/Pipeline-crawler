// Kørsler mod mock-serveren (start den først: dotnet run --project src/MockServer).
// Composition root: kun her vælges de konkrete klasser og lagene kobles sammen.
//
//   dotnet run --project src/Crawler.Experiments                 én kørsel med udskrift (som før)
//   dotnet run --project src/Crawler.Experiments -- matrix       samtidighed x behandlingstid, 3 gentagelser
//   dotnet run --project src/Crawler.Experiments -- long 0.05    lang kørsel (stabilitet og hukommelse over tid)
//
// Det andet argument er mock-serverens FailureRate. Det gemmes kun i rådata, så den målte fejlrate
// kan sammenlignes med den, serveren er startet med (--Mock:FailureRate=0.05).
using System.Globalization;
using Crawler.Experiments;
using Crawler.Pipeline.Data;
using Crawler.Pipeline.Logic;

var mode = args.Length > 0 ? args[0] : "single";
var serverFailureRate = args.Length > 1 ? double.Parse(args[1], CultureInfo.InvariantCulture) : 0.0;

var config = new CrawlerConfig(
    StartUrl: "http://localhost:5080/page/0",
    MaxPages: 5000,
    MaxConcurrentRequests: 8,
    ProducerCount: 2,
    ConsumerCount: 4,
    QueueCapacity: 16,
    RequestTimeout: TimeSpan.FromSeconds(5),
    ProcessingDelayMs: 0);

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

using var fetcher = new HttpPageFetcher(config.RequestTimeout);
var reporter = new ConsoleReporter();

if (mode == "single")
{
    var pipeline = new CrawlPipeline(config, fetcher);
    reporter.Attach(pipeline);
    await pipeline.RunAsync(cts.Token);
    reporter.PrintSummary(pipeline.Counters, cts.IsCancellationRequested);
    return;
}

var runner = new ExperimentRunner(fetcher);
var store = new CsvResultStore(Path.Combine("results", $"{DateTime.Now:yyyy-MM-dd_HHmm}_{mode}"));
var setups = new List<RunSetup>();

if (mode == "matrix")
{
    // Underspørgsmål 3: antal samtidige hent og behandlingstid i consumerne.
    int[] concurrency = [1, 2, 4, 8, 16, 32, 64];
    int[] processingDelayMs = [0, 5, 20];
    const int repetitions = 3;

    foreach (var delay in processingDelayMs)
        foreach (var c in concurrency)
            for (var rep = 1; rep <= repetitions; rep++)
                setups.Add(new RunSetup("matrix", rep, serverFailureRate,
                    config with { MaxPages = 1000, MaxConcurrentRequests = c, ProcessingDelayMs = delay }));
}
else if (mode == "long")
{
    // Stabilitet: mange sider, så hukommelsen kan følges over tid. Kræver --Mock:PageCount=50000.
    setups.Add(new RunSetup("long", 1, serverFailureRate, config with { MaxPages = 50000, MaxConcurrentRequests = 16 }));
}
else
{
    Console.WriteLine($"Ukendt tilstand '{mode}'. Brug single, matrix eller long.");
    return;
}

// Opvarmning (gemmes ikke), så JIT og forbindelser ikke tæller med i første måling.
await runner.RunAsync(new RunSetup("warmup", 0, serverFailureRate, config with { MaxPages = 200 }), cts.Token);

for (var i = 0; i < setups.Count && !cts.IsCancellationRequested; i++)
{
    var result = await runner.RunAsync(setups[i], cts.Token);
    store.Save(result);
    reporter.PrintRun(i + 1, setups.Count, result);
}
