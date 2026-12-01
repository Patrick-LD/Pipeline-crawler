using System.Collections.Concurrent;
using System.Diagnostics;

namespace Crawler.Pipeline.Logic;

// GRASP Controller for én målt kørsel: opretter en ny pipeline, lytter på dens events (Observer)
// og måler samlet tid, latens og hukommelse. Selve pipelinen er uændret.
public sealed class ExperimentRunner(IPageFetcher fetcher)
{
    private const double Mb = 1024 * 1024;
    private static readonly TimeSpan SampleInterval = TimeSpan.FromMilliseconds(500);

    public async Task<RunResult> RunAsync(RunSetup setup, CancellationToken ct)
    {
        // Creator: ny pipeline pr. kørsel, så frontier, kø og tællere starter forfra.
        var pipeline = new CrawlPipeline(setup.Config, fetcher);
        var latencies = new ConcurrentQueue<double>(); // mange consumers skriver samtidig
        pipeline.PageProcessed += (_, latency) => latencies.Enqueue(latency.TotalMilliseconds);

        var managedBefore = GC.GetTotalMemory(forceFullCollection: true) / Mb;
        var stopwatch = Stopwatch.StartNew();
        using var stopSampling = new CancellationTokenSource();
        var sampling = SampleAsync(pipeline.Counters, stopwatch, stopSampling.Token);

        await pipeline.RunAsync(ct);

        stopwatch.Stop();
        stopSampling.Cancel();
        var samples = await sampling;
        var managedAfter = GC.GetTotalMemory(forceFullCollection: true) / Mb; // det, der stadig er i live

        var sorted = latencies.Order().ToArray();
        return new RunResult(
            setup,
            pipeline.Counters,
            ct.IsCancellationRequested,
            stopwatch.Elapsed.TotalSeconds,
            sorted.Length > 0 ? sorted.Average() : 0,
            Percentile(sorted, 0.50),
            Percentile(sorted, 0.95),
            managedBefore,
            managedAfter,
            samples.Max(s => s.ManagedMb),
            samples.Max(s => s.WorkingSetMb),
            samples);
    }

    // Kun denne ene task skriver i listen, og den læses først, når tasken er færdig. Derfor er en List nok.
    private static async Task<List<RunSample>> SampleAsync(CrawlCounters counters, Stopwatch stopwatch, CancellationToken ct)
    {
        var samples = new List<RunSample>();
        using var timer = new PeriodicTimer(SampleInterval);
        try
        {
            do samples.Add(Sample(counters, stopwatch));
            while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException)
        {
            // Kørslen er slut.
        }
        samples.Add(Sample(counters, stopwatch)); // sidste punkt ved kørslens afslutning
        return samples;
    }

    private static RunSample Sample(CrawlCounters c, Stopwatch stopwatch) => new(
        stopwatch.Elapsed.TotalSeconds,
        c.Processed,
        c.FetchFailed,
        GC.GetTotalMemory(forceFullCollection: false) / Mb,
        Environment.WorkingSet / Mb);

    // Nearest-rank: den mindste værdi, som p af målingerne er mindre end eller lig med.
    private static double Percentile(double[] sorted, double p) =>
        sorted.Length == 0 ? 0 : sorted[Math.Max(0, (int)Math.Ceiling(p * sorted.Length) - 1)];
}
