using System.Diagnostics;
using System.Globalization;
using System.Text;
using Crawler.Experiments.Logic;

namespace Crawler.Experiments.Data;

// Datalaget: ejer child-processen. Logikken beder kun om start og stop.
public sealed class MockServerHost(string solutionRoot) : IMockServer, IDisposable
{
    private const string ReadyUrl = "http://localhost:5080/page/0";
    private readonly string _project = Path.Combine(solutionRoot, "src", "MockServer", "MockServer.csproj");
    private readonly object _gate = new();
    private readonly HttpClient _ready = new() { Timeout = TimeSpan.FromSeconds(2) };
    private readonly StringBuilder _tail = new();
    private Process? _process;
    private MockConfig? _config;
    private bool _built;

    public bool IsRunning
    {
        get
        {
            lock (_gate)
                return _process is { HasExited: false };
        }
    }

    public async Task StartAsync(MockConfig config, CancellationToken ct)
    {
        Process? previous = null;
        lock (_gate)
        {
            if (_process is { HasExited: false } && _config == config)
                return;
            previous = _process;
            _process = null;
            _config = null;
        }

        Kill(previous);
        await EnsureBuiltAsync(ct);

        var process = Create(config);
        lock (_gate)
        {
            _process = process;
            _config = config;
            _tail.Clear();
        }

        try
        {
            await WaitUntilReadyAsync(process, ct);
        }
        catch
        {
            Stop();
            throw;
        }
    }

    public void Stop()
    {
        Process? process;
        lock (_gate)
        {
            process = _process;
            _process = null;
            _config = null;
        }

        Kill(process);
    }

    public void Dispose()
    {
        Stop();
        _ready.Dispose();
    }

    private async Task EnsureBuiltAsync(CancellationToken ct)
    {
        if (_built)
            return;

        var psi = new ProcessStartInfo("dotnet", $"build {Quote(_project)} -c Release --nologo")
        {
            WorkingDirectory = solutionRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Kunne ikke starte dotnet build.");
        var output = process.StandardOutput.ReadToEndAsync(ct);
        var error = process.StandardError.ReadToEndAsync(ct);
        try
        {
            await process.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            throw;
        }

        var text = (await output) + (await error);
        if (process.ExitCode != 0)
            throw new InvalidOperationException("Mock-serveren kunne ikke bygges (Release)." + Environment.NewLine + text);
        _built = true;
    }

    private Process Create(MockConfig config)
    {
        var culture = CultureInfo.InvariantCulture;
        var arguments = string.Join(' ',
            "run", "-c", "Release", "--no-build",
            "--project", Quote(_project),
            "--",
            $"--Mock:LatencyMs={config.LatencyMs}",
            $"--Mock:FailureRate={config.FailureRate.ToString("0.########", culture)}",
            $"--Mock:PageCount={config.PageCount}",
            $"--Mock:LinksPerPage={config.LinksPerPage}",
            $"--Mock:PageSizeBytes={config.PageSizeBytes}");

        var psi = new ProcessStartInfo("dotnet", arguments)
        {
            WorkingDirectory = solutionRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.Environment["ASPNETCORE_URLS"] = "http://localhost:5080";

        var process = Process.Start(psi) ?? throw new InvalidOperationException("Kunne ikke starte mock-serveren.");
        process.OutputDataReceived += (_, e) => Remember(e.Data);
        process.ErrorDataReceived += (_, e) => Remember(e.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return process;
    }

    private async Task WaitUntilReadyAsync(Process process, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(90);
        while (DateTime.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();
            if (process.HasExited)
            {
                process.WaitForExit();
                throw new InvalidOperationException("Mock-serveren stoppede, før den svarede." + Environment.NewLine + Tail());
            }

            try
            {
                using var response = await _ready.GetAsync(ReadyUrl, ct);
                return;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException)
            {
                // Processen er startet, men lytter ikke endnu.
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested)
            {
                // Det enkelte kald fik timeout. Prøv igen, indtil fristen er nået.
            }

            await Task.Delay(200, ct);
        }

        throw new TimeoutException("Mock-serveren svarede ikke på " + ReadyUrl + " inden for 90 sekunder." + Environment.NewLine + Tail());
    }

    private void Remember(string? line)
    {
        if (line is null)
            return;
        lock (_tail)
        {
            _tail.AppendLine(line);
            if (_tail.Length > 4000)
                _tail.Remove(0, _tail.Length - 4000);
        }
    }

    private string Tail()
    {
        lock (_tail)
            return _tail.ToString();
    }

    private static void Kill(Process? process)
    {
        if (process is null)
            return;
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
            process.WaitForExit(5000);
        }
        catch (InvalidOperationException)
        {
            // Processen var allerede væk.
        }
        finally
        {
            process.Dispose();
        }
    }

    private static string Quote(string value) => "\"" + value + "\"";
}
