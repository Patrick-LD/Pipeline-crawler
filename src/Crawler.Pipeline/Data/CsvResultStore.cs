using System.Globalization;
using Crawler.Pipeline.Logic;

namespace Crawler.Pipeline.Data;

// Datalaget: gemmer rådata som CSV, så resultaterne kan genskabes og analyseres bagefter.
// runs.csv har én linje pr. kørsel, samples.csv har målepunkterne over tid for alle kørsler.
public sealed class CsvResultStore : IResultStore
{
    private readonly string _runsFile;
    private readonly string _samplesFile;

    public CsvResultStore(string directory)
    {
        Directory.CreateDirectory(directory);
        _runsFile = Path.Combine(directory, "runs.csv");
        _samplesFile = Path.Combine(directory, "samples.csv");

        File.WriteAllText(_runsFile,
            "Experiment;Repetition;ServerFailureRate;MaxPages;MaxConcurrentRequests;ProcessingDelayMs;ProducerCount;ConsumerCount;QueueCapacity;" +
            "Cancelled;ElapsedS;PagesPerSecond;MeanLatencyMs;MedianLatencyMs;P95LatencyMs;MaxQueueLength;" +
            "ManagedMbBefore;ManagedMbAfter;PeakManagedMb;PeakWorkingSetMb;" +
            "Scheduled;Fetched;FetchFailed;Written;Processed;ProcessingFailed;MeasuredFailureRate;CountersBalance\n");
        File.WriteAllText(_samplesFile,
            "Experiment;Repetition;MaxConcurrentRequests;ProcessingDelayMs;ElapsedS;Processed;FetchFailed;ManagedMb;WorkingSetMb\n");
    }

    public void Save(RunResult r)
    {
        var s = r.Setup;
        var c = r.Counters;
        File.AppendAllText(_runsFile, Line(
            s.Experiment, s.Repetition, s.ServerFailureRate, s.Config.MaxPages, s.Config.MaxConcurrentRequests,
            s.Config.ProcessingDelayMs, s.Config.ProducerCount, s.Config.ConsumerCount, s.Config.QueueCapacity,
            r.Cancelled, r.ElapsedSeconds, r.PagesPerSecond, r.MeanLatencyMs, r.MedianLatencyMs, r.P95LatencyMs, c.MaxQueueLength,
            r.ManagedMbBefore, r.ManagedMbAfter, r.PeakManagedMb, r.PeakWorkingSetMb,
            c.Scheduled, c.Fetched, c.FetchFailed, c.Written, c.Processed, c.ProcessingFailed, r.MeasuredFailureRate, r.CountersBalance));

        File.AppendAllLines(_samplesFile, r.Samples.Select(p => Line(
            s.Experiment, s.Repetition, s.Config.MaxConcurrentRequests, s.Config.ProcessingDelayMs,
            p.ElapsedSeconds, p.Processed, p.FetchFailed, p.ManagedMb, p.WorkingSetMb).TrimEnd('\n')));
    }

    // Semikolon og punktum som decimaltegn, så filen kan læses ens uanset sprogindstilling.
    private static string Line(params object[] values) =>
        string.Join(";", values.Select(v => v switch
        {
            double d => d.ToString("0.###", CultureInfo.InvariantCulture),
            _ => Convert.ToString(v, CultureInfo.InvariantCulture)
        })) + "\n";
}
