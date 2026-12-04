namespace Crawler.Experiments.Logic;

// DIP: sessionen kender kun disse grænseflader. Data- og UI-laget leverer implementationerne.
public interface ICrawlMeasurer
{
    Task<Measurement> MeasureAsync(CrawlSetup setup, CancellationToken ct);
}

// En ny fetcher pr. kørsel. En delt HttpClient kan genbruge en forbindelse, serveren allerede har lukket.
public interface IPageFetcherFactory
{
    IDisposable Open(out Crawler.Pipeline.Logic.IPageFetcher fetcher);
}

public interface IMockServer
{
    bool IsRunning { get; }
    Task StartAsync(MockConfig config, CancellationToken ct);
    void Stop();
}

public interface IServerCalibrator
{
    Task<Calibration> MeasureAsync(string experiment, MockConfig mock, CancellationToken ct);
}

public interface IResultStore
{
    string Folder { get; }
    void WriteRun(Measurement measurement, int repetition, int discardedAttempts);
    void WriteStability(int crawlNumber, double sessionSeconds, Measurement measurement);
    void WriteCalibration(Calibration calibration);
}

public interface IRunLog
{
    void Info(string message);
    void Discarded(string experiment, string setup, string attempt);
    void RunFinished(string experiment, string setup, int repetition, double seconds, double pagesPerSecond, bool checksOk);
}
