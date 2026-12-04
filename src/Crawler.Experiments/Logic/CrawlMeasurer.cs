using System.Collections.Concurrent;
using System.Diagnostics;
using Crawler.Pipeline.Logic;

namespace Crawler.Experiments.Logic;

// SRP: måler én kørsel. En ny pipeline hver gang, så frontier og tællere starter forfra.
public sealed class CrawlMeasurer(IPageFetcherFactory fetchers) : ICrawlMeasurer
{
    private const double BytesPerMb = 1024d * 1024d;

    public async Task<Measurement> MeasureAsync(CrawlSetup setup, CancellationToken ct)
    {
        using var lease = fetchers.Open(out var fetcher);
        var pipeline = new CrawlPipeline(setup.Pipeline, fetcher);
        var latencies = new ConcurrentQueue<double>();
        // Handleren gør kun dette. Køen tåler, at flere consumers skriver samtidig.
        pipeline.PageProcessed += (_, latency) => latencies.Enqueue(latency.TotalMilliseconds);

        var startedAt = DateTimeOffset.Now;
        var clock = Stopwatch.StartNew();
        using var stopSampling = new CancellationTokenSource();
        var sampling = SamplePeakBytesAsync(stopSampling.Token);

        try
        {
            await pipeline.RunAsync(ct);
        }
        finally
        {
            clock.Stop();
            await stopSampling.CancelAsync();
        }

        var peakBytes = await sampling;
        var afterBytes = ManagedBytes(forceFullCollection: true);
        var samples = latencies.ToArray();
        var counters = pipeline.Counters;
        var elapsed = clock.Elapsed.TotalSeconds;

        return new Measurement(
            setup,
            startedAt,
            elapsed,
            counters.Scheduled,
            counters.Fetched,
            counters.FetchFailed,
            counters.Written,
            counters.Processed,
            counters.ProcessingFailed,
            counters.MaxQueueLength,
            elapsed > 0 ? counters.Processed / elapsed : 0,
            LatencyStats.From(samples),
            peakBytes / BytesPerMb,
            afterBytes / BytesPerMb,
            counters.Scheduled == counters.Fetched + counters.FetchFailed
                && counters.Fetched == counters.Written
                && counters.Written == counters.Processed,
            samples);
    }

    // Kun denne task læser hukommelsen. Peak er det højeste af prøverne.
    private static async Task<long> SamplePeakBytesAsync(CancellationToken ct)
    {
        long peak = 0;
        void Observe()
        {
            var bytes = ManagedBytes(forceFullCollection: false);
            if (bytes > peak)
                peak = bytes;
        }

        Observe();
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
                Observe();
        }
        catch (OperationCanceledException)
        {
            // Kørslen er slut. Den sidste prøve tages nedenfor.
        }

        Observe();
        return peak;
    }

    // Runtime kan levere et negativt tal, når bogføringen midlertidigt går under nul. Det er ikke en måling.
    private static long ManagedBytes(bool forceFullCollection)
    {
        var bytes = GC.GetTotalMemory(forceFullCollection);
        return bytes < 0 ? 0 : bytes;
    }
}
