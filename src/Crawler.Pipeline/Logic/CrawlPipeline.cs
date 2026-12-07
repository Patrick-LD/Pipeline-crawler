using System.Diagnostics;
using System.Threading.Channels;

namespace Crawler.Pipeline.Logic;

// Ingen Console her. Brugerfladen får besked via events.
public sealed class CrawlPipeline(CrawlerConfig config, IPageFetcher fetcher)
{
    private readonly Frontier _frontier = new(config.MaxPages);
    private readonly LinkExtractor _links = new(config.StartUrl);
    private readonly PageProcessor _processor = new();
    private readonly SemaphoreSlim _slots = new(config.MaxConcurrentRequests);
    private readonly Channel<PageResult> _queue = Channel.CreateBounded<PageResult>(
        new BoundedChannelOptions(config.QueueCapacity) { FullMode = BoundedChannelFullMode.Wait });

    public CrawlCounters Counters { get; } = new();

    public event Action<string, Exception>? FetchFailed;
    public event Action<string, TimeSpan>? PageProcessed;

    public async Task RunAsync(CancellationToken ct)
    {
        Schedule(config.StartUrl);

        var producers = Enumerable.Range(0, config.ProducerCount).Select(_ => ProduceAsync(ct)).ToArray();
        // Consumers får ikke brugerens token: sider, der allerede ligger på køen, skal behandles.
        var consumers = Enumerable.Range(0, config.ConsumerCount).Select(_ => ConsumeAsync()).ToArray();

        try
        {
            await Task.WhenAll(producers);
        }
        finally
        {
            // Også hvis en producer fejler: ellers lukkes køen aldrig, og consumers venter for evigt.
            // Alle pladser kan først tages, når hvert igangværende hent har givet sin tilbage.
            for (var i = 0; i < config.MaxConcurrentRequests; i++)
                await _slots.WaitAsync(CancellationToken.None);
            _queue.Writer.Complete();
        }

        await Task.WhenAll(consumers);
    }

    private void Schedule(string url)
    {
        if (_frontier.Add(url))
            Interlocked.Increment(ref Counters.scheduled);
    }

    private async Task ProduceAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var url in _frontier.ReadAllAsync(ct))
            {
                await _slots.WaitAsync(ct);
                _ = FetchAsync(url, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Ctrl+C: stop med at tage nye URL'er.
        }
    }

    private async Task FetchAsync(string url, CancellationToken ct)
    {
        try
        {
            var html = await fetcher.FetchAsync(url, ct);
            var fetchedAt = Stopwatch.GetTimestamp();
            Interlocked.Increment(ref Counters.fetched);

            foreach (var link in _links.Extract(url, html))
                Schedule(link);

            await _queue.Writer.WriteAsync(new PageResult(url, html, fetchedAt), ct);
            Interlocked.Increment(ref Counters.written);
            Counters.ObserveQueueLength(_queue.Reader.Count);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Annullering er et stop, ikke en fejl.
        }
        catch (Exception ex)
        {
            // 404, 503 og timeout. Fejlede hent kommer ikke på køen.
            Interlocked.Increment(ref Counters.fetchFailed);
            try { FetchFailed?.Invoke(url, ex); } catch { /* en lytter må ikke vælte hentet */ }
        }
        finally
        {
            _frontier.MarkDone(); // efter links er lagt i frontieren, så den ikke lukker for tidligt
            _slots.Release();     // også ved fejl, ellers kan nedlukningen ikke tage alle pladser
        }
    }

    private async Task ConsumeAsync()
    {
        await foreach (var page in _queue.Reader.ReadAllAsync())
        {
            if (config.ProcessingDelayMs > 0)
                await Task.Delay(config.ProcessingDelayMs);

            try
            {
                _processor.Process(page.Content);
                PageProcessed?.Invoke(page.Url, Stopwatch.GetElapsedTime(page.FetchedAt));
            }
            catch
            {
                // En fejl i én side (eller i en lytter) stopper ikke consumeren.
                Interlocked.Increment(ref Counters.processingFailed);
            }
            Interlocked.Increment(ref Counters.processed);
        }
    }
}
