using System.Globalization;

namespace Crawler.Experiments.Ui;

public sealed record ExperimentCommand(string Experiment, int Repetitions, double Minutes);

// UI-laget: læser argumenterne. Kender ikke pipelinen.
public static class CommandLine
{
    public const string Usage =
        """
        Brug: dotnet run -c Release --project src/Crawler.Experiments -- <skalering|backpressure|fejl|stabilitet|alle> [--reps 5] [--minutes 30]
        """;

    public static ExperimentCommand Parse(string[] args)
    {
        string? experiment = null;
        var repetitions = 5;
        var minutes = 30d;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--reps":
                    repetitions = int.Parse(Next(args, ref i), CultureInfo.InvariantCulture);
                    break;
                case "--minutes":
                    minutes = double.Parse(Next(args, ref i), CultureInfo.InvariantCulture);
                    break;
                default:
                    if (experiment is not null)
                        throw new ArgumentException($"Ukendt argument '{args[i]}'.");
                    experiment = args[i];
                    break;
            }
        }

        if (experiment is null)
            throw new ArgumentException("Mangler eksperiment.");
        if (experiment is not ("skalering" or "backpressure" or "fejl" or "stabilitet" or "alle"))
            throw new ArgumentException($"Ukendt eksperiment '{experiment}'.");
        if (repetitions < 1)
            throw new ArgumentException("--reps skal være mindst 1.");
        if (minutes <= 0)
            throw new ArgumentException("--minutes skal være større end 0.");

        return new ExperimentCommand(experiment, repetitions, minutes);
    }

    private static string Next(string[] args, ref int i)
    {
        if (i + 1 >= args.Length)
            throw new ArgumentException($"Mangler værdi efter {args[i]}.");
        return args[++i];
    }
}
