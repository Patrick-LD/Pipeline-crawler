using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Crawler.Experiments.Logic;

namespace Crawler.Experiments.Data;

// Pure Fabrication: CSV er ikke pipelinens ansvar. Alle tal skrives med punktum som decimaltegn.
public sealed class ResultFiles : IResultStore
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly string _runs;
    private readonly string _latencies;
    private readonly string _stability;
    private readonly string _calibration;

    public string Folder { get; }

    public ResultFiles(string folder)
    {
        Folder = folder;
        Directory.CreateDirectory(folder);
        _runs = Path.Combine(folder, "runs.csv");
        _latencies = Path.Combine(folder, "latencies.csv");
        _stability = Path.Combine(folder, "stability.csv");
        _calibration = Path.Combine(folder, "calibration.csv");

        File.WriteAllText(_runs,
            "eksperiment,opsaetning,gentagelse,forkastede_forsoeg,tidspunkt,start_url,max_pages,max_concurrent_requests,producer_count,consumer_count,queue_capacity,request_timeout_s,processing_delay_ms,mock_latency_ms,mock_failure_rate,mock_page_count,mock_links_per_page,mock_page_size_bytes,samlet_tid_s,scheduled,fetched,fetch_failed,written,processed,processing_failed,gennemstroemning,hent_pr_sekund,latens_gns_ms,latens_median_ms,latens_p95_ms,latens_max_ms,hoejeste_hukommelse_mb,hukommelse_efter_gc_mb,hoejeste_koelaengde,kontroller_ok" + Environment.NewLine,
            Utf8);
        File.WriteAllText(_latencies, "eksperiment,opsaetning,gentagelse,latens_ms" + Environment.NewLine, Utf8);
        File.WriteAllText(_stability,
            "crawl_nr,forloebet_s,crawl_s,hukommelse_efter_gc_mb,hoejeste_hukommelse_mb,scheduled,fetched,fetch_failed,written,processed,processing_failed,hoejeste_koelaengde,kontroller_ok,startside_fejlede,max_pages,max_concurrent_requests,processing_delay_ms,mock_failure_rate" + Environment.NewLine,
            Utf8);
        File.WriteAllText(_calibration,
            "eksperiment,mock_latency_ms,mock_failure_rate,median_ms,gns_ms,min_ms,max_ms" + Environment.NewLine,
            Utf8);
    }

    public void WriteEnvironment(string solutionRoot)
    {
        var commit = GitCommit(solutionRoot);
        var text = string.Join(Environment.NewLine,
            "dato: " + DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", Invariant),
            "os: " + RuntimeInformation.OSDescription,
            "cpu_kerner: " + Environment.ProcessorCount.ToString(Invariant),
            "dotnet: " + RuntimeInformation.FrameworkDescription,
            "git_commit: " + commit);
        File.WriteAllText(Path.Combine(Folder, "environment.txt"), text + Environment.NewLine, Utf8);
    }

    public void WriteRun(Measurement m, int repetition, int discardedAttempts)
    {
        var p = m.Setup.Pipeline;
        var mock = m.Setup.Mock;
        Append(_runs, Line(
            m.Setup.Experiment, m.Setup.Name, repetition, discardedAttempts,
            m.StartedAt.ToString("yyyy-MM-ddTHH:mm:ss", Invariant),
            p.StartUrl, p.MaxPages, p.MaxConcurrentRequests, p.ProducerCount, p.ConsumerCount, p.QueueCapacity,
            p.RequestTimeout.TotalSeconds, p.ProcessingDelayMs,
            mock.LatencyMs, mock.FailureRate, mock.PageCount, mock.LinksPerPage, mock.PageSizeBytes,
            m.ElapsedSeconds, m.Scheduled, m.Fetched, m.FetchFailed, m.Written, m.Processed, m.ProcessingFailed,
            m.PagesPerSecond, m.FetchesPerSecond, m.Latency.MeanMs, m.Latency.MedianMs, m.Latency.P95Ms, m.Latency.MaxMs,
            m.PeakMemoryMb, m.MemoryAfterGcMb, m.MaxQueueLength, m.ChecksOk));

        using var writer = new StreamWriter(_latencies, append: true, Utf8);
        foreach (var latency in m.LatenciesMs)
            writer.WriteLine(Line(m.Setup.Experiment, m.Setup.Name, repetition, latency));
    }

    public void WriteStability(int crawlNumber, double sessionSeconds, Measurement m)
    {
        var p = m.Setup.Pipeline;
        Append(_stability, Line(
            crawlNumber, sessionSeconds, m.ElapsedSeconds,
            m.MemoryAfterGcMb, m.PeakMemoryMb,
            m.Scheduled, m.Fetched, m.FetchFailed, m.Written, m.Processed, m.ProcessingFailed,
            m.MaxQueueLength, m.ChecksOk, m.StartPageFailed,
            p.MaxPages, p.MaxConcurrentRequests, p.ProcessingDelayMs, m.Setup.Mock.FailureRate));
    }

    public void WriteCalibration(Calibration calibration)
    {
        var mock = calibration.Mock;
        Append(_calibration, Line(
            calibration.Experiment, mock.LatencyMs, mock.FailureRate,
            calibration.MedianMs, calibration.MeanMs, calibration.MinMs, calibration.MaxMs));
    }

    private static void Append(string path, string line)
    {
        using var writer = new StreamWriter(path, append: true, Utf8);
        writer.WriteLine(line);
    }

    private static string Line(params object[] values) => string.Join(",", values.Select(Cell));

    private static string Cell(object value) => value switch
    {
        double number => number.ToString("0.######", Invariant),
        bool flag => flag ? "true" : "false",
        string text when text.Contains(',') || text.Contains('"') => "\"" + text.Replace("\"", "\"\"") + "\"",
        IFormattable formattable => formattable.ToString(null, Invariant) ?? "",
        _ => Convert.ToString(value, Invariant) ?? ""
    };

    private static string GitCommit(string solutionRoot)
    {
        try
        {
            var psi = new ProcessStartInfo("git", "rev-parse HEAD")
            {
                WorkingDirectory = solutionRoot,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var process = Process.Start(psi);
            if (process is null)
                return "ikke-tilgaengelig";
            var output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit(5000);
            return process.ExitCode == 0 && output.Length > 0 ? output : "ikke-tilgaengelig";
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return "ikke-tilgaengelig";
        }
    }
}
