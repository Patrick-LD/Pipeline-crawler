using Crawler.Pipeline.Logic;

namespace Crawler.Experiments;

// UI-laget: det eneste sted med Console. Lytter på pipelinens events (Observer).
public sealed class ConsoleReporter
{
    private long _latencyTicks; // summen af latens fra hentning til færdig behandling
    private int _latencyCount;  // antal PageProcessed-events (kun sider, der lykkedes)

    public void Attach(CrawlPipeline pipeline)
    {
        pipeline.FetchFailed += (url, ex) => Console.WriteLine($"Fejl: {url} ({ex.Message})");
        pipeline.PageProcessed += (_, latency) =>
        {
            // Mange consumers samtidig, derfor Interlocked.
            Interlocked.Add(ref _latencyTicks, latency.Ticks);
            Interlocked.Increment(ref _latencyCount);
        };
    }

    // Én linje pr. målt kørsel. Rådata ligger i CSV-filerne.
    public void PrintRun(int number, int total, RunResult r)
    {
        var cfg = r.Setup.Config;
        Console.WriteLine(
            $"[{number}/{total}] samtidige={cfg.MaxConcurrentRequests,2} behandling={cfg.ProcessingDelayMs,2}ms  " +
            $"{r.PagesPerSecond,7:F1} sider/s  latens gns={r.MeanLatencyMs:F1} p95={r.P95LatencyMs:F1} ms  " +
            $"maxKø={r.Counters.MaxQueueLength,2}  peak={r.PeakManagedMb:F1} MB  fejlrate={r.MeasuredFailureRate:P1}  " +
            $"tæller går op={r.CountersBalance}{(r.Cancelled ? "  (annulleret)" : "")}");
    }

    public void PrintSummary(CrawlCounters c, bool cancelled)
    {
        Console.WriteLine($"Planlagt: {c.Scheduled}  Hentet: {c.Fetched}  HentFejlet: {c.FetchFailed}");
        Console.WriteLine($"Skrevet: {c.Written}  Behandlet: {c.Processed}  BehandlingFejlet: {c.ProcessingFailed}");
        Console.WriteLine($"Højeste kølængde: {c.MaxQueueLength}");
        if (_latencyCount > 0)
            Console.WriteLine($"Gns. latens: {TimeSpan.FromTicks(_latencyTicks / _latencyCount).TotalMilliseconds:F1} ms");

        if (cancelled)
        {
            // Huller efter Ctrl+C er stop, ikke tab.
            Console.WriteLine($"Annulleret. Ikke hentet: {c.Scheduled - c.Fetched - c.FetchFailed}  Ikke nået køen: {c.Fetched - c.Written}");
            return;
        }

        Console.WriteLine($"Planlagt = Hentet + HentFejlet: {c.Scheduled == c.Fetched + c.FetchFailed}");
        Console.WriteLine($"Hentet = Skrevet: {c.Fetched == c.Written}");
        Console.WriteLine($"Skrevet = Behandlet: {c.Written == c.Processed}");
    }
}
