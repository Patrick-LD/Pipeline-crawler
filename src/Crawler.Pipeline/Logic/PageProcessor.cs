using System.Text.RegularExpressions;

namespace Crawler.Pipeline.Logic;

public sealed record PageSummary(string Title, int WordCount);

// SRP: den simple behandling af én side, adskilt fra køen og trådene.
public sealed partial class PageProcessor
{
    [GeneratedRegex("<title>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex Title();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tag();

    public PageSummary Process(string html)
    {
        var title = Title().Match(html).Groups[1].Value.Trim();
        var words = Tag().Replace(html, " ").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        return new PageSummary(title, words);
    }
}
