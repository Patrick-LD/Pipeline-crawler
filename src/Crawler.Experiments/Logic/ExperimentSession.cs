namespace Crawler.Experiments.Logic;

// GRASP Controller: rækkefølgen af server, opvarmning, gentagelser og stabilitet.
// Selve målingen, filerne og processen ligger udenfor.
public sealed class ExperimentSession(ICrawlMeasurer measurer, IMockServer server, IServerCalibrator calibrator, IResultStore store, IRunLog log)
{
    public async Task RunAsync(IReadOnlyList<ExperimentGroup> groups, int repetitions, double minutes, CancellationToken ct)
    {
        try
        {
            foreach (var group in groups)
            {
                try
                {
                    if (group.IsStability)
                        await RunStabilityAsync(group.Setups[0], minutes, ct);
                    else
                        await RunMeasuredAsync(group.Setups, repetitions, ct);
                }
                finally
                {
                    server.Stop();
                }

                if (ct.IsCancellationRequested)
                    break;
            }
        }
        finally
        {
            server.Stop();
        }
    }

    private async Task RunMeasuredAsync(IReadOnlyList<CrawlSetup> setups, int repetitions, CancellationToken ct)
    {
        await CalibrateAsync(setups[0], ct);

        foreach (var setup in setups)
        {
            ct.ThrowIfCancellationRequested();
            await server.StartAsync(setup.Mock, ct);

            if (!await WarmupAsync(setup, ct))
                return;

            for (var rep = 1; rep <= repetitions; rep++)
            {
                var (measured, discarded) = await MeasureUntilValidAsync(setup, $"gentagelse={rep}", ct);
                if (measured is null)
                    return;

                store.WriteRun(measured, rep, discarded);
                log.RunFinished(setup.Experiment, setup.Name, rep, measured.ElapsedSeconds, measured.PagesPerSecond, measured.ChecksOk);
                CollectBetweenRuns();
            }
        }
    }

    // Hvert crawl gemmes. Den første kørsel er ikke opvarmning: serien skal vise hukommelsen fra start.
    private async Task RunStabilityAsync(CrawlSetup setup, double minutes, CancellationToken ct)
    {
        await CalibrateAsync(setup, ct);
        CollectBetweenRuns();

        var limit = TimeSpan.FromMinutes(minutes);
        var session = System.Diagnostics.Stopwatch.StartNew();
        var crawl = 0;
        while (session.Elapsed < limit && !ct.IsCancellationRequested)
        {
            crawl++;
            var measured = await measurer.MeasureAsync(setup, ct);
            if (ct.IsCancellationRequested)
                return;

            EnsureServerAlive();
            store.WriteStability(crawl, session.Elapsed.TotalSeconds, measured);
            log.RunFinished(setup.Experiment, setup.Name, crawl, measured.ElapsedSeconds, measured.PagesPerSecond, measured.ChecksOk);
            CollectBetweenRuns();
        }
    }

    private async Task<bool> WarmupAsync(CrawlSetup setup, CancellationToken ct)
    {
        log.Info($"{setup.Experiment} {setup.Name} opvarmning");
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var measured = await measurer.MeasureAsync(setup, ct);
            if (ct.IsCancellationRequested)
                return false;
            EnsureServerAlive();
            CollectBetweenRuns();
            if (!measured.StartPageFailed)
                return true;
            log.Discarded(setup.Experiment, setup.Name, "opvarmning");
        }
    }

    // En kørsel, hvor startsiden fejlede, gemmes ikke. Den tælles og prøves igen.
    private async Task<(Measurement? Measurement, int Discarded)> MeasureUntilValidAsync(CrawlSetup setup, string attempt, CancellationToken ct)
    {
        var discarded = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var measured = await measurer.MeasureAsync(setup, ct);
            if (ct.IsCancellationRequested)
                return (null, discarded);
            EnsureServerAlive();
            if (!measured.StartPageFailed)
                return (measured, discarded);
            discarded++;
            log.Discarded(setup.Experiment, setup.Name, attempt);
            CollectBetweenRuns();
        }
    }

    private async Task CalibrateAsync(CrawlSetup setup, CancellationToken ct)
    {
        await server.StartAsync(setup.Mock, ct);
        log.Info($"{setup.Experiment} kalibrering");
        var calibration = await calibrator.MeasureAsync(setup.Experiment, setup.Mock, ct);
        store.WriteCalibration(calibration);
    }

    private void EnsureServerAlive()
    {
        if (!server.IsRunning)
            throw new InvalidOperationException("Mock-serveren stoppede under kørslen.");
    }

    private static void CollectBetweenRuns()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }
}
