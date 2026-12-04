using System.Diagnostics;
using System.Net;
using Crawler.Experiments.Logic;

namespace Crawler.Experiments.Data;

// Måler mock-serverens faktiske svartid, før en gruppe går i gang.
public sealed class MockLatencyProbe : IServerCalibrator
{
    private const int Samples = 50;

    public async Task<Calibration> MeasureAsync(string experiment, MockConfig mock, CancellationToken ct)
    {
        var samples = new List<double>(Samples);
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };

        for (var id = 0; id < Samples; id++)
        {
            var clock = Stopwatch.StartNew();
            using var response = await http.GetAsync($"http://localhost:5080/page/{id}", ct);
            clock.Stop();
            if (response.StatusCode == HttpStatusCode.OK)
                samples.Add(clock.Elapsed.TotalMilliseconds);
        }

        if (samples.Count == 0)
            return new Calibration(experiment, mock, 0, 0, 0, 0);

        var values = samples.ToArray();
        var stats = LatencyStats.From(values);
        return new Calibration(experiment, mock, stats.MedianMs, stats.MeanMs, values.Min(), stats.MaxMs);
    }
}