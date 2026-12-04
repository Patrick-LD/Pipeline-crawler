using System.Globalization;
using Crawler.Experiments.Logic;

namespace Crawler.Experiments.Ui;

// UI-laget: det eneste sted, der skriver til konsollen under en måling.
public sealed class ConsoleStatus : IRunLog
{
    public void Info(string message) => Console.WriteLine(message);

    public void Discarded(string experiment, string setup, string attempt) =>
        Console.WriteLine($"{experiment} {setup} {attempt} forkastet (startsiden fejlede)");

    public void RunFinished(string experiment, string setup, int repetition, double seconds, double pagesPerSecond, bool checksOk)
    {
        var line = (FormattableString)$"{experiment} {setup} gentagelse={repetition} tid={seconds:0.###}s gennemstroemning={pagesPerSecond:0.###} kontroller_ok={(checksOk ? "true" : "false")}";
        Console.WriteLine(line.ToString(CultureInfo.InvariantCulture));
    }
}
