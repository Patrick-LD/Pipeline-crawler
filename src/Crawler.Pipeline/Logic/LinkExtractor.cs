using AngleSharp.Html.Parser;

namespace Crawler.Pipeline.Logic;

// SRP / Protected Variations: finder links på samme host. AngleSharp parser HTML'en som en browser,
// så resten af pipelinen ved ikke, hvordan links findes.
public sealed class LinkExtractor(string startUrl)
{
    private readonly string _host = new Uri(startUrl).Host;

    public IEnumerable<string> Extract(string pageUrl, string html)
    {
        var baseUri = new Uri(pageUrl);
        // Ny parser pr. side: mange fetch-tasks kalder Extract samtidig, og så deler de ingen tilstand.
        var document = new HtmlParser().ParseDocument(html);

        foreach (var a in document.QuerySelectorAll("a[href]"))
        {
            if (Uri.TryCreate(baseUri, a.GetAttribute("href"), out var uri) && uri.Host == _host)
                yield return uri.GetLeftPart(UriPartial.Query); // uden #fragment
        }
    }
}
