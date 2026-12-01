namespace Crawler.Pipeline.Logic;

public sealed record CrawlerConfig(
    string StartUrl,
    int MaxPages,
    int MaxConcurrentRequests,
    int ProducerCount,
    int ConsumerCount,
    int QueueCapacity,
    TimeSpan RequestTimeout,
    int ProcessingDelayMs = 0);

// Beskeden i sidekøen. FetchedAt er Stopwatch.GetTimestamp() fra da siden blev hentet.
public sealed record PageResult(string Url, string Content, long FetchedAt);
