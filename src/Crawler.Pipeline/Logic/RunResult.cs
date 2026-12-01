namespace Crawler.Pipeline.Logic;

// Hvad der køres: eksperimentets navn, gentagelse nr., mock-serverens fejlrate og pipelinens opsætning.
public sealed record RunSetup(string Experiment, int Repetition, double ServerFailureRate, CrawlerConfig Config);

// Ét målepunkt under kørslen (tages hvert halve sekund).
public sealed record RunSample(double ElapsedSeconds, int Processed, int FetchFailed, double ManagedMb, double WorkingSetMb);

// Information Expert: resultatet af én kørsel ved selv, hvordan de afledte tal beregnes.
public sealed record RunResult(
    RunSetup Setup,
    CrawlCounters Counters,
    bool Cancelled,
    double ElapsedSeconds,
    double MeanLatencyMs,
    double MedianLatencyMs,
    double P95LatencyMs,
    double ManagedMbBefore,
    double ManagedMbAfter,
    double PeakManagedMb,
    double PeakWorkingSetMb,
    IReadOnlyList<RunSample> Samples)
{
    // Gennemstrømning: behandlede sider pr. sekund (definition i synopsens afsnit 1.3).
    public double PagesPerSecond => ElapsedSeconds > 0 ? Counters.Processed / ElapsedSeconds : 0;

    // Sammenlignes med mock-serverens FailureRate (stabilitet).
    public double MeasuredFailureRate => Counters.Scheduled > 0 ? (double)Counters.FetchFailed / Counters.Scheduled : 0;

    // Robusthed: tællerne skal gå op (planlagt = hentet + fejlet, hentet = skrevet, skrevet = behandlet).
    public bool CountersBalance =>
        Counters.Scheduled == Counters.Fetched + Counters.FetchFailed
        && Counters.Fetched == Counters.Written
        && Counters.Written == Counters.Processed;
}
