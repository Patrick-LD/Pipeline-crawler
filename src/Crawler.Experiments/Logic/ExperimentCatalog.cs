using Crawler.Pipeline.Logic;

namespace Crawler.Experiments.Logic;

// OCP: en ny måleserie er data her. Sessionen, der kører dem, ændres ikke.
public static class ExperimentCatalog
{
    public const string StartUrl = "http://localhost:5080/page/0";
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);

    private const int Producers = 2;
    private const int Consumers = 4;
    private const int QueueCapacity = 16;
    private const int PageSizeBytes = 2048;

    public static IReadOnlyList<ExperimentGroup> Select(string name) => name switch
    {
        "skalering" => new[] { Scaling() },
        "backpressure" => new[] { Backpressure() },
        "fejl" => new[] { Failures() },
        "stabilitet" => new[] { Stability() },
        "alle" => new[] { Scaling(), Backpressure(), Failures(), Stability() },
        _ => throw new ArgumentException($"Ukendt eksperiment '{name}'.")
    };

    private static ExperimentGroup Scaling() => new("skalering",
        new[] { 1, 4, 8, 16, 32, 64 }.Select(n => Setup("skalering", $"samtidige={n}", n, delayMs: 0, maxPages: 5000, failureRate: 0)).ToArray(),
        IsStability: false);

    private static ExperimentGroup Backpressure() => new("backpressure",
        new[] { 0, 5, 10, 20, 40 }.Select(ms => Setup("backpressure", $"behandling={ms}", concurrent: 8, ms, maxPages: 5000, failureRate: 0)).ToArray(),
        IsStability: false);

    private static ExperimentGroup Failures() => new("fejl",
        new[] { 0d, 0.05, 0.2 }.Select(rate => Setup("fejl", $"fejlrate={Rate(rate)}", concurrent: 8, delayMs: 0, maxPages: 5000, rate)).ToArray(),
        IsStability: false);

    private static ExperimentGroup Stability() => new("stabilitet",
        [Setup("stabilitet", "behandling=5 fejlrate=0.05", concurrent: 8, delayMs: 5, maxPages: 2000, failureRate: 0.05)],
        IsStability: true);

    private static CrawlSetup Setup(string experiment, string name, int concurrent, int delayMs, int maxPages, double failureRate) =>
        new(experiment, name, new CrawlerConfig(
            StartUrl,
            maxPages,
            concurrent,
            Producers,
            Consumers,
            QueueCapacity,
            RequestTimeout,
            delayMs), new MockConfig(50, failureRate, 10000, 5, PageSizeBytes));

    private static string Rate(double rate) => rate.ToString("0.########", System.Globalization.CultureInfo.InvariantCulture);
}
