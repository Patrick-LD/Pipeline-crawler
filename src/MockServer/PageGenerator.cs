using System.Text;

namespace MockServer;

// Samme id giver altid samme HTML.
public sealed class HtmlPageGenerator(MockSettings settings)
{
    public string Generate(int id)
    {
        // Samme id giver altid samme links, så kørsler kan gentages.
        var rng = new Random(id);
        var links = new StringBuilder(settings.LinksPerPage * 32);
        for (var i = 0; i < settings.LinksPerPage; i++)
            links.Append("<a href=\"/page/").Append(rng.Next(settings.PageCount)).Append("\"></a>");

        var filler = Math.Max(0, settings.PageSizeBytes - links.Length);
        return $"<html><body>{links}<p>{new string('x', filler)}</p></body></html>";
    }
}
