using Crawler.Pipeline.Logic;

namespace Crawler.Experiments.Logic;

// Information Expert: én opsætning ved selv, hvilke tal der hører til pipelinen og mock-serveren.
public sealed record MockConfig(int LatencyMs, double FailureRate, int PageCount, int LinksPerPage, int PageSizeBytes);

public sealed record CrawlSetup(string Experiment, string Name, CrawlerConfig Pipeline, MockConfig Mock);

public sealed record ExperimentGroup(string Name, IReadOnlyList<CrawlSetup> Setups, bool IsStability);

// Information Expert: latens-tallene beregnes her, ikke i CSV-laget.
public readonly record struct LatencyStats(double MeanMs, double MedianMs, double P95Ms, double MaxMs, double MinMs)
{
    public static LatencyStats From(double[] values)
    {
        if (values.Length == 0)
            return new(0, 0, 0, 0, 0);

        var sorted = (double[])values.Clone();
        Array.Sort(sorted);
        return new(sorted.Average(), Percentile(sorted, 0.50), Percentile(sorted, 0.95), sorted[^1], sorted[0]);
    }

    // Nearest-rank: den mindste værdi, som p af målingerne er mindre end eller lig med.
    private static double Percentile(double[] sorted, double p)
    {
        var rank = (int)Math.Ceiling(p * sorted.Length);
        var index = Math.Clamp(rank, 1, sorted.Length) - 1;
        return sorted[index];
    }
}

// Én målt kørsel. LatenciesMs er råtal fra PageProcessed, i den rækkefølge de blev færdige.
public sealed record Measurement(
    CrawlSetup Setup,
    DateTimeOffset StartedAt,
    double ElapsedSeconds,
    int Scheduled,
    int Fetched,
    int FetchFailed,
    int Written,
    int Processed,
    int ProcessingFailed,
    int MaxQueueLength,
    LatencyStats Latency,
    double PeakMemoryMb,
    double MemoryAfterGcMb,
    double[] LatenciesMs)
{
    // Gennemstrømning tæller behandlede sider. Hent pr. sekund tæller også de kald, der fik fejl.
    public double PagesPerSecond => ElapsedSeconds > 0 ? Processed / ElapsedSeconds : 0;

    public double FetchesPerSecond => ElapsedSeconds > 0 ? (Fetched + FetchFailed) / ElapsedSeconds : 0;

    public bool ChecksOk =>
        Scheduled == Fetched + FetchFailed
        && Fetched == Written
        && Written == Processed;

    // Startsiden fik 503, så der aldrig blev fundet links. Pipelinen prøver ikke igen.
    public bool StartPageFailed => Scheduled == 1 && FetchFailed == 1;
}

public sealed record Calibration(string Experiment, MockConfig Mock, double MedianMs, double MeanMs, double MinMs, double MaxMs);
