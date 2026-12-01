namespace MockServer;

// SRP: har kun ansvaret for at lave sidens indhold.
// DIP/OCP: endpointet afhænger af interfacet, så indholdet kan skiftes uden at ændre endpointet.
public interface IPageGenerator
{
    string Generate(int id);
}

public sealed class HtmlPageGenerator(MockSettings settings) : IPageGenerator
{
    public string Generate(int id)
    {
        // Samme id giver altid samme links, så kørsler kan gentages.
        var rng = new Random(id);
        var links = string.Concat(Enumerable.Range(0, settings.LinksPerPage)
            .Select(_ => $"<a href=\"/page/{rng.Next(settings.PageCount)}\"></a>"));
        var filler = new string('x', Math.Max(0, settings.PageSizeBytes - links.Length));

        return $"<html><body>{links}<p>{filler}</p></body></html>";
    }
}
